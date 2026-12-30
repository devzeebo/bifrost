import { readFile, writeFile } from 'node:fs/promises'
import path from 'node:path'
import { pathToFileURL } from 'node:url'

const inputRoot = process.env.ORCHESTRAION_INPUT?.trim() || '/agent/input'
const outputRoot = process.env.ORCHESTRAION_OUTPUT?.trim() || '/agent/output'
const runSpecPath = path.join(inputRoot, 'run-spec.json')
const bodyPath = path.join(inputRoot, 'body.mjs')
const outputsPath = path.join(outputRoot, 'outputs.json')

let runSpec
try {
  runSpec = JSON.parse(await readFile(runSpecPath, 'utf8'))
} catch (error) {
  console.error(`failed to read run-spec.json: ${error instanceof Error ? error.message : error}`)
  process.exit(1)
}

let mod
try {
  mod = await import(pathToFileURL(bodyPath).href)
} catch (error) {
  console.error(`failed to import body.mjs: ${error instanceof Error ? error.message : error}`)
  process.exit(1)
}

if (typeof mod.handler !== 'function') {
  console.error('script body must export a function named handler')
  process.exit(1)
}

let result
try {
  result = await mod.handler(runSpec)
} catch (error) {
  console.error(`handler failed: ${error instanceof Error ? error.message : error}`)
  process.exit(1)
}

try {
  await writeFile(outputsPath, `${JSON.stringify(result ?? null, null, 2)}\n`, 'utf8')
} catch (error) {
  console.error(`failed to write outputs.json: ${error instanceof Error ? error.message : error}`)
  process.exit(1)
}
