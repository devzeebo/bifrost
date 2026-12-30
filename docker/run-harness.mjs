#!/usr/bin/env node
/**
 * Worker harness entrypoint: reads run-spec.json from ORCHESTRAION_INPUT (/agent/input),
 * runs the agent harness (or passthrough), writes outputs/transcripts under ORCHESTRAION_OUTPUT.
 * ORCHESTRAION_WORKSPACE remains the editable workspace mount root (/workspace).
 */
import { readFile, writeFile, readdir, mkdir } from 'node:fs/promises'
import path from 'node:path'
import { pathToFileURL } from 'node:url'

const inputRoot = process.env.ORCHESTRAION_INPUT?.trim() || '/agent/input'
const outputRoot = process.env.ORCHESTRAION_OUTPUT?.trim() || '/agent/output'
const runSpecPath = path.join(inputRoot, 'run-spec.json')
const outputsPath = path.join(outputRoot, 'outputs.json')
const mode = (process.env.ORCHESTRAION_HARNESS_MODE || 'agent').trim().toLowerCase()
const DEFAULT_FIREWORKS_MODEL = 'accounts/fireworks/models/llama-v3p1-70b-instruct'
const DEFAULT_FIREWORKS_BASE_URL = 'https://api.fireworks.ai/inference/v1'

let runSpec
try {
  runSpec = JSON.parse(await readFile(runSpecPath, 'utf8'))
} catch (error) {
  console.error(
    `harness failed to start: failed to read run-spec.json: ${error instanceof Error ? error.message : error}`,
  )
  process.exit(1)
}

const data = runSpec?.data ?? {}
const inputs = data?.inputs ?? {}
const primaryDir = path.join(inputRoot, 'primary')
const skillsDir = path.join(inputRoot, 'skills')

// The node's primary skill is its main prompt and leads the instructions.
// Supporting skills follow in directory order.
async function loadSkillInstructions() {
  const parts = []
  try {
    const primary = await readFile(path.join(primaryDir, 'SKILL.md'), 'utf8')
    parts.push(`# Primary instructions\n\n${primary}`)
  } catch {
    // no primary skill on this node
  }
  let entries
  try {
    entries = await readdir(skillsDir, { withFileTypes: true })
  } catch {
    return parts.join('\n\n')
  }
  for (const entry of entries) {
    if (!entry.isDirectory()) {
      continue
    }
    const skillPath = path.join(skillsDir, entry.name, 'SKILL.md')
    try {
      const markdown = await readFile(skillPath, 'utf8')
      parts.push(`# Skill ${entry.name}\n\n${markdown}`)
    } catch {
      // missing file is ignored here; worker already failed the run if fetch/write failed
    }
  }
  return parts.join('\n\n')
}

function readPortSchemas(portsNode) {
  if (!Array.isArray(portsNode)) {
    return []
  }
  const ports = []
  for (const port of portsNode) {
    if (port === null || typeof port !== 'object') {
      continue
    }
    const name = typeof port.name === 'string' ? port.name.trim() : ''
    if (!name) {
      continue
    }
    const schema =
      typeof port.schema === 'string'
        ? port.schema
        : port.schema === null || port.schema === undefined
          ? ''
          : JSON.stringify(port.schema)
    ports.push({ name, schema })
  }
  return ports
}

function decodeModelReturn(text) {
  if (typeof text !== 'string') {
    return text ?? null
  }

  const trimmed = text.trim()
  if (!trimmed) {
    return { result: text }
  }

  try {
    return JSON.parse(trimmed)
  } catch {
    return { result: text }
  }
}

function parseStructuredOutputs(text) {
  if (typeof text !== 'string') {
    throw new Error('structured output response was not text')
  }
  const trimmed = text.trim()
  if (!trimmed) {
    throw new Error('structured output response was empty')
  }
  try {
    return JSON.parse(trimmed)
  } catch (error) {
    throw new Error(
      `structured output response was not valid JSON: ${error instanceof Error ? error.message : error}`,
    )
  }
}

async function writeOutputs(value) {
  await writeFile(outputsPath, `${JSON.stringify(value ?? null, null, 2)}\n`, 'utf8')
}

if (mode === 'passthrough') {
  try {
    await writeOutputs(inputs)
    process.exit(0)
  } catch (error) {
    console.error(`failed to write outputs.json: ${error instanceof Error ? error.message : error}`)
    process.exit(1)
  }
}

const agentRoot = process.env.ORCHESTRAION_AGENT_ROOT?.trim() || '/opt/orchestraion/agent'

let createHarness
let createOpenAIModelClient
let buildHarnessInputPrompt
let composeHarnessOutputJsonSchema
try {
  const harnessUrl = pathToFileURL(path.join(agentRoot, 'packages/harness/dist/index.mjs')).href
  const harness = await import(harnessUrl)
  createHarness = harness.createHarness
  createOpenAIModelClient = harness.createOpenAIModelClient
  buildHarnessInputPrompt = harness.buildHarnessInputPrompt
  composeHarnessOutputJsonSchema = harness.composeHarnessOutputJsonSchema
} catch (error) {
  console.error(
    `harness failed to start: agent harness not available at ${agentRoot}: ${error instanceof Error ? error.message : error}`,
  )
  process.exit(1)
}

const transcriptFolder = path.join(outputRoot, 'transcripts')
await mkdir(outputRoot, { recursive: true })
await mkdir(transcriptFolder, { recursive: true })

const skillInstructions = await loadSkillInstructions()
const structuredCompletionInstructions = `# Completion

Tools are optional helpers. As soon as you can fill every required field of the structured output schema, stop calling tools and emit that JSON object as your final message. Do not keep exploring once you already have enough evidence to answer.

Format the final message as clean, multiline JSON. Inside JSON string values, prefer backticks or single quotes instead of double quotes (or escape literal double quotes as \`\\"\`), because an unescaped \`"\` closes the JSON string early under strict schema decoding.`

const modelOverride =
  process.env.ORCHESTRAION_HARNESS_MODEL?.trim() || process.env.OPENAI_MODEL?.trim() || ''
const model = modelOverride || DEFAULT_FIREWORKS_MODEL
const maxTurns = Number.parseInt(process.env.ORCHESTRAION_HARNESS_MAX_TURNS || '8', 10)

let engines = []
try {
  const fireworksUrl = pathToFileURL(
    path.join(agentRoot, 'packages/engine-fireworks/dist/index.mjs'),
  ).href
  const fireworks = await import(fireworksUrl)
  const engine = fireworks.default ?? fireworks.fireworksEngine
  if (engine) {
    engines = [engine]
  }
} catch {
  // engines optional when the model client can run without them
}

const apiKey =
  process.env.OPENAI_API_KEY?.trim() ||
  process.env.ORCHESTRAION_AI_API_KEY?.trim() ||
  process.env.ORCHESTRAION_API_KEY?.trim()

if (!apiKey) {
  console.error('harness failed to start: OPENAI_API_KEY (or ORCHESTRAION_AI_API_KEY) is not configured')
  process.exit(1)
}

if (process.env.ORCHESTRAION_AI_BASE_URL?.trim() && !process.env.OPENAI_BASE_URL?.trim()) {
  process.env.OPENAI_BASE_URL = process.env.ORCHESTRAION_AI_BASE_URL.trim()
}

// Default model is Fireworks; pair it with the Fireworks endpoint unless overridden.
if (!process.env.OPENAI_BASE_URL?.trim() && model === DEFAULT_FIREWORKS_MODEL) {
  process.env.OPENAI_BASE_URL = DEFAULT_FIREWORKS_BASE_URL
}

async function loadToolsForProfile(profile) {
  if (profile !== 'plan' && profile !== 'implement' && profile !== 'review') {
    return []
  }

  const tools = []
  const codegraphUrl = pathToFileURL(
    path.join(agentRoot, 'packages/tool-codegraph/dist/index.mjs'),
  ).href
  const codegraph = await import(codegraphUrl)
  const codegraphTools = Array.isArray(codegraph.default)
    ? codegraph.default
    : codegraph.default?.tools
  if (!Array.isArray(codegraphTools)) {
    throw new Error('tool-codegraph must default-export Tool[]')
  }
  tools.push(...codegraphTools)

  if (profile === 'review') {
    const diffUrl = pathToFileURL(
      path.join(agentRoot, 'packages/tool-pr-diff/dist/index.mjs'),
    ).href
    const diff = await import(diffUrl)
    const diffTools = Array.isArray(diff.default) ? diff.default : diff.default?.tools
    if (!Array.isArray(diffTools)) {
      throw new Error('tool-pr-diff must default-export Tool[]')
    }
    tools.push(...diffTools)
  }

  if (profile === 'implement') {
    const writeUrl = pathToFileURL(
      path.join(agentRoot, 'packages/tool-write/dist/index.mjs'),
    ).href
    const write = await import(writeUrl)
    const writeTools = Array.isArray(write.default) ? write.default : write.default?.tools
    if (!Array.isArray(writeTools)) {
      throw new Error('tool-write must default-export Tool[]')
    }
    const markStale =
      typeof codegraph.markCodegraphStale === 'function' ? codegraph.markCodegraphStale : () => {}
    tools.push(
      ...writeTools.map((tool) => ({
        ...tool,
        execute: async (args) => {
          const output = await tool.execute(args)
          markStale()
          return output
        },
      })),
    )
  }

  return tools
}

const toolProfile =
  typeof data?.node?.spec?.toolProfile === 'string'
    ? data.node.spec.toolProfile.trim().toLowerCase()
    : ''

const inputPorts = readPortSchemas(data?.node?.inputs)
const outputPorts = readPortSchemas(data?.node?.outputs)

let outputJsonSchema
try {
  outputJsonSchema = composeHarnessOutputJsonSchema(outputPorts)
} catch (error) {
  console.error(
    `harness failed to start: ${error instanceof Error ? error.message : error}`,
  )
  process.exit(1)
}

const prompt =
  typeof buildHarnessInputPrompt === 'function'
    ? buildHarnessInputPrompt(
        inputs && typeof inputs === 'object' && !Array.isArray(inputs) ? inputs : {},
        inputPorts,
      )
    : JSON.stringify(inputs, null, 2)

const instructionParts = []
if (skillInstructions) {
  instructionParts.push(skillInstructions)
}
if (outputJsonSchema) {
  instructionParts.push(structuredCompletionInstructions)
}
const instructions = instructionParts.join('\n\n')

let result
try {
  const tools = await loadToolsForProfile(toolProfile)
  const client = createOpenAIModelClient({
    engines,
    apiKey,
  })
  const harness = createHarness({
    client,
    model,
    tools,
    maxTurns: Number.isFinite(maxTurns) && maxTurns > 0 ? maxTurns : 8,
    transcriptFolder,
    ...(instructions ? { instructions } : {}),
    ...(outputJsonSchema ? { outputJsonSchema } : {}),
  })
  result = await harness.run(prompt)
} catch (error) {
  console.error(`harness failed: ${error instanceof Error ? error.message : error}`)
  process.exit(1)
}

switch (result.status) {
  case 'completed':
    try {
      const outputs = outputJsonSchema
        ? parseStructuredOutputs(result.text)
        : decodeModelReturn(result.text)
      await writeOutputs(outputs)
      process.exit(0)
    } catch (error) {
      console.error(
        `failed to write outputs.json: ${error instanceof Error ? error.message : error}`,
      )
      process.exit(1)
    }
    break
  case 'refused':
    try {
      await writeOutputs(decodeModelReturn(result.text))
      process.exit(1)
    } catch (error) {
      console.error(
        `failed to write outputs.json: ${error instanceof Error ? error.message : error}`,
      )
      process.exit(1)
    }
    break
  case 'max_turns':
    console.error('harness reached the maximum number of turns')
    process.exit(1)
    break
  case 'failed':
    console.error(`harness failed: ${result.error?.message ?? 'unknown error'}`)
    process.exit(1)
    break
  default:
    console.error(`harness failed: unexpected status ${result.status}`)
    process.exit(1)
}
