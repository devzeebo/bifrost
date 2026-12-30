import type {
  NodeDefinition,
  WorkflowConnection,
  WorkflowDrawing,
  WorkflowNode,
  WorkflowPort,
} from './types'

/** Graph edits an editor applies; delegate workflows swap in their own spare-port and inheritance rules. */
export type DrawingOperations = {
  readonly upsertNode: (drawing: WorkflowDrawing, node: WorkflowNode) => WorkflowDrawing
  readonly removeNode: (drawing: WorkflowDrawing, nodeId: string) => WorkflowDrawing
  readonly removePort: (drawing: WorkflowDrawing, nodeId: string, portId: string) => WorkflowDrawing
  readonly addConnection: (
    drawing: WorkflowDrawing,
    outputPortId: string,
    inputPortId: string,
  ) => WorkflowDrawing
  readonly removeConnection: (drawing: WorkflowDrawing, connectionId: string) => WorkflowDrawing
}

export const WORK_ITEM_INPUT_STYLE = 'work-item-input'
export const GATE_STYLE = 'gate'
export const RETRY_STYLE = 'retry'
export const WORKFLOW_OUTPUT_STYLE = 'output'
export const EXECUTE_WORKFLOW_STYLE = 'execute-workflow'

export const WORKFLOW_OUTPUT_PORT = 'output'

/** Fixed TypeScript type on the work-item-input output port. */
export const WORK_ITEM_OUTPUT_SCHEMA = 'object'

export const WORK_ITEM_METADATA_WORKFLOW_ID_KEY = 'workflowId'

export const ORCHESTRAION_NODE_IMAGE = 'orchestraion/node'

export const SCRIPT_IMAGES = [ORCHESTRAION_NODE_IMAGE] as const

export const RETRY_INPUT_PORT = 'input'
export const RETRY_RETRY_PORT = 'retry'
export const RETRY_OUTPUT_PORT = 'out'

export type SkillRef = {
  readonly capabilityId: string
  readonly skillVersionId?: string
}

export type ScriptSpecFields = {
  readonly image: string
  readonly body: string
}

export type HarnessSpecFields = {
  /** The node's main prompt. Its SKILL.md is the agent's primary instructions. */
  readonly primarySkill: SkillRef | null
  /** Supporting skills, appended after the primary skill. */
  readonly skills: readonly SkillRef[]
}

export const isWorkItemInputNode = (node: WorkflowNode): boolean =>
  node.definition?.style === WORK_ITEM_INPUT_STYLE

export const isGateNode = (node: WorkflowNode): boolean => node.definition?.style === GATE_STYLE

export const isRetryNode = (node: WorkflowNode): boolean => node.definition?.style === RETRY_STYLE

export const isInlineNode = (node: WorkflowNode): boolean => isGateNode(node) || isRetryNode(node)

export const isWorkflowOutputNode = (node: WorkflowNode): boolean =>
  node.definition?.style === WORKFLOW_OUTPUT_STYLE

export const isExecuteWorkflowNode = (node: WorkflowNode): boolean =>
  node.definition?.style === EXECUTE_WORKFLOW_STYLE

/** Nodes the author cannot delete or reshape: the work item entry and the workflow output. */
export const isStaticNode = (node: WorkflowNode): boolean =>
  isWorkItemInputNode(node) || isWorkflowOutputNode(node)

/** The static exit node; its single input port inherits the type of whatever feeds it. */
export const createWorkflowOutputNode = (input?: {
  readonly id?: string
  readonly inputPortId?: string
  readonly x?: number
  readonly y?: number
}): WorkflowNode => ({
  id: input?.id ?? crypto.randomUUID(),
  name: 'Output',
  position: { x: input?.x ?? 640, y: input?.y ?? 40 },
  inputs: [blankPort(input?.inputPortId ?? crypto.randomUUID(), WORKFLOW_OUTPUT_PORT)],
  outputs: [],
  definition: { style: WORKFLOW_OUTPUT_STYLE, spec: null },
})

/**
 * Sets every output-node input port to the schema of the output port feeding it (`unknown` when
 * unconnected), mirroring the server so the panel shows the inherited type before saving.
 */
export const syncInheritedPortSchemas = (drawing: WorkflowDrawing): WorkflowDrawing => {
  const outputSchemas = new Map<string, string>()
  for (const node of drawing.nodes) {
    for (const port of node.outputs) {
      outputSchemas.set(port.id, port.schema)
    }
  }
  const feeders = new Map(
    drawing.connections.map((connection) => [connection.inputPortId, connection.outputPortId]),
  )
  let changed = false
  const nodes = drawing.nodes.map((node) => {
    if (!isWorkflowOutputNode(node)) {
      return node
    }
    const inputs = node.inputs.map((port) => {
      const feeder = feeders.get(port.id)
      const schema = (feeder !== undefined ? outputSchemas.get(feeder) : undefined) ?? 'unknown'
      return schema === port.schema ? port : { ...port, schema }
    })
    if (inputs.every((port, index) => port === node.inputs[index])) {
      return node
    }
    changed = true
    return { ...node, inputs }
  })
  return changed ? { ...drawing, nodes } : drawing
}

export const createWorkItemInputNode = (input?: {
  readonly id?: string
  readonly outputPortId?: string
  readonly x?: number
  readonly y?: number
  readonly inputSchema?: string
}): WorkflowNode => ({
  id: input?.id ?? crypto.randomUUID(),
  name: 'Work item',
  position: { x: input?.x ?? 40, y: input?.y ?? 40 },
  inputs: [],
  outputs: [
    {
      id: input?.outputPortId ?? crypto.randomUUID(),
      name: 'work item',
      schema: WORK_ITEM_OUTPUT_SCHEMA,
    },
  ],
  definition: {
    style: WORK_ITEM_INPUT_STYLE,
    spec: { inputSchema: input?.inputSchema ?? 'unknown' },
  },
})

export const emptyDrawing = (id: string, name = 'Untitled workflow'): WorkflowDrawing => ({
  id,
  name,
  nodes: [createWorkItemInputNode(), createWorkflowOutputNode()],
  connections: [],
})

export const snapshotDrawing = (drawing: WorkflowDrawing): string =>
  JSON.stringify({
    id: drawing.id,
    name: drawing.name,
    nodes: drawing.nodes,
    connections: drawing.connections,
  })

export const isDrawingDirty = (
  drawing: WorkflowDrawing,
  baselineSnapshot: string | null,
): boolean => baselineSnapshot !== null && snapshotDrawing(drawing) !== baselineSnapshot

export const createBlankNode = (input: {
  readonly id?: string
  readonly name?: string
  readonly x: number
  readonly y: number
}): WorkflowNode => {
  const inputPortId = crypto.randomUUID()
  const outputPortId = crypto.randomUUID()
  return {
    id: input.id ?? crypto.randomUUID(),
    name: input.name ?? 'New node',
    position: { x: input.x, y: input.y },
    inputs: [blankPort(inputPortId, 'in')],
    outputs: [blankPort(outputPortId, 'out')],
    definition: {
      style: 'script',
      spec: buildScriptSpec({ image: ORCHESTRAION_NODE_IMAGE, body: '' }),
    },
  }
}

export const blankPort = (id: string, name: string): WorkflowPort => ({
  id,
  name,
  schema: 'unknown',
})

/** Next free port label: `in`, `in2`, `in3`, … */
export const nextUniquePortName = (
  base: string,
  existing: readonly { readonly name: string }[],
): string => {
  const taken = new Set(existing.map((port) => port.name))
  if (!taken.has(base)) {
    return base
  }
  let n = 2
  while (taken.has(`${base}${n}`)) {
    n += 1
  }
  return `${base}${n}`
}

export const upsertNode = (
  drawing: WorkflowDrawing,
  node: WorkflowNode,
): WorkflowDrawing => ({
  ...drawing,
  nodes: drawing.nodes.some((existing) => existing.id === node.id)
    ? drawing.nodes.map((existing) => (existing.id === node.id ? node : existing))
    : [...drawing.nodes, node],
})

export const removeNode = (drawing: WorkflowDrawing, nodeId: string): WorkflowDrawing => {
  const node = drawing.nodes.find((candidate) => candidate.id === nodeId)
  if (!node || isStaticNode(node)) {
    return drawing
  }
  const removedPorts = new Set([
    ...node.inputs.map((port) => port.id),
    ...node.outputs.map((port) => port.id),
  ])
  return syncInheritedPortSchemas({
    ...drawing,
    nodes: drawing.nodes.filter((candidate) => candidate.id !== nodeId),
    connections: drawing.connections.filter(
      (connection) =>
        !removedPorts.has(connection.inputPortId) &&
        !removedPorts.has(connection.outputPortId),
    ),
  })
}

export const removePort = (
  drawing: WorkflowDrawing,
  nodeId: string,
  portId: string,
): WorkflowDrawing => {
  const node = drawing.nodes.find((candidate) => candidate.id === nodeId)
  if (!node || isStaticNode(node)) {
    return drawing
  }
  const nextNode: WorkflowNode = {
    ...node,
    inputs: node.inputs.filter((port) => port.id !== portId),
    outputs: node.outputs.filter((port) => port.id !== portId),
  }
  if (nextNode.inputs.length === node.inputs.length && nextNode.outputs.length === node.outputs.length) {
    return drawing
  }
  return syncInheritedPortSchemas(
    ensureGateSpareInputs({
      ...upsertNode(drawing, nextNode),
      connections: drawing.connections.filter(
        (connection) => connection.inputPortId !== portId && connection.outputPortId !== portId,
      ),
    }),
  )
}

export const moveNode = (
  drawing: WorkflowDrawing,
  nodeId: string,
  x: number,
  y: number,
): WorkflowDrawing => {
  const node = drawing.nodes.find((candidate) => candidate.id === nodeId)
  if (!node) {
    return drawing
  }
  return upsertNode(drawing, {
    ...node,
    position: { x, y },
  })
}

export const addConnection = (
  drawing: WorkflowDrawing,
  outputPortId: string,
  inputPortId: string,
): WorkflowDrawing => {
  if (
    drawing.connections.some(
      (connection) =>
        connection.outputPortId === outputPortId && connection.inputPortId === inputPortId,
    )
  ) {
    return drawing
  }

  const outputOwner = findPortOwner(drawing, outputPortId)
  const inputOwner = findPortOwner(drawing, inputPortId)
  if (
    !outputOwner ||
    !inputOwner ||
    outputOwner.kind !== 'output' ||
    inputOwner.kind !== 'input' ||
    outputOwner.node.id === inputOwner.node.id
  ) {
    return drawing
  }

  const connection: WorkflowConnection = {
    id: crypto.randomUUID(),
    outputPortId,
    inputPortId,
  }
  const withConnection: WorkflowDrawing = {
    ...drawing,
    connections: [
      ...drawing.connections.filter((existing) => existing.inputPortId !== inputPortId),
      connection,
    ],
  }
  return syncInheritedPortSchemas(ensureGateSpareInputs(withConnection))
}

export const removeConnection = (
  drawing: WorkflowDrawing,
  connectionId: string,
): WorkflowDrawing =>
  syncInheritedPortSchemas({
    ...drawing,
    connections: drawing.connections.filter((connection) => connection.id !== connectionId),
  })

export const findPortOwner = (
  drawing: WorkflowDrawing,
  portId: string,
): { readonly node: WorkflowNode; readonly kind: 'input' | 'output' } | null => {
  for (const node of drawing.nodes) {
    if (node.inputs.some((port) => port.id === portId)) {
      return { node, kind: 'input' }
    }
    if (node.outputs.some((port) => port.id === portId)) {
      return { node, kind: 'output' }
    }
  }
  return null
}

const readSkillRef = (entry: unknown): SkillRef | null => {
  if (!isRecord(entry) || typeof entry.capabilityId !== 'string' || entry.capabilityId === '') {
    return null
  }
  const skillVersionId =
    typeof entry.skillVersionId === 'string' && entry.skillVersionId !== ''
      ? entry.skillVersionId
      : undefined
  return { capabilityId: entry.capabilityId, ...(skillVersionId ? { skillVersionId } : {}) }
}

export const readSkills = (spec: unknown): readonly SkillRef[] => {
  if (!isRecord(spec) || !Array.isArray(spec.skills)) {
    return []
  }
  return spec.skills.flatMap((entry) => {
    const skill = readSkillRef(entry)
    return skill ? [skill] : []
  })
}

export const readScriptSpec = (spec: unknown): ScriptSpecFields => {
  const record = isRecord(spec) ? spec : null
  const image =
    record && typeof record.image === 'string' && record.image !== ''
      ? record.image
      : ORCHESTRAION_NODE_IMAGE
  const body = record && typeof record.body === 'string' ? record.body : ''
  return { image, body }
}

export const buildScriptSpec = (fields: {
  readonly image: string
  readonly body: string
}): Record<string, unknown> => ({
  image: fields.image || ORCHESTRAION_NODE_IMAGE,
  body: fields.body,
})

export const readHarnessSpec = (spec: unknown): HarnessSpecFields => {
  const record = isRecord(spec) ? spec : null
  const primarySkill = record ? readSkillRef(record.primarySkill) : null
  return { primarySkill, skills: readSkills(spec) }
}

export const buildHarnessSpec = (fields: {
  readonly primarySkill: SkillRef | null
  readonly skills: readonly SkillRef[]
}): Record<string, unknown> => {
  const spec: Record<string, unknown> = {}
  const [primary] = serializeSkills(fields.primarySkill ? [fields.primarySkill] : []) ?? []
  if (primary) {
    spec.primarySkill = primary
  }
  const skills = serializeSkills(fields.skills)
  if (skills) {
    spec.skills = skills
  }
  return spec
}

export type GateSpecFields = {
  readonly body: string
}

export type RetrySpecFields = {
  readonly maxRetries: number
}

export const readGateSpec = (spec: unknown): GateSpecFields => {
  const record = isRecord(spec) ? spec : null
  const body = record && typeof record.body === 'string' ? record.body : ''
  return { body }
}

export const buildGateSpec = (fields: { readonly body: string }): Record<string, unknown> => ({
  body: fields.body,
})

export const readRetrySpec = (spec: unknown): RetrySpecFields => {
  const record = isRecord(spec) ? spec : null
  const maxRetries =
    record && typeof record.maxRetries === 'number' && Number.isFinite(record.maxRetries)
      ? Math.max(1, Math.floor(record.maxRetries))
      : 3
  return { maxRetries }
}

export const buildRetrySpec = (fields: {
  readonly maxRetries: number
}): Record<string, unknown> => ({
  maxRetries: Math.max(1, Math.floor(fields.maxRetries)),
})

/** Keep one unbound input on every gate so authors can always drag a new target. */
export const ensureGateSpareInputs = (drawing: WorkflowDrawing): WorkflowDrawing => {
  const connected = new Set(drawing.connections.map((connection) => connection.inputPortId))
  let changed = false
  const nodes = drawing.nodes.map((node) => {
    if (!isGateNode(node)) {
      return node
    }
    if (node.inputs.some((port) => !connected.has(port.id))) {
      return node
    }
    changed = true
    const spare = blankPort(crypto.randomUUID(), nextUniquePortName('in', node.inputs))
    return { ...node, inputs: [...node.inputs, spare] }
  })
  return changed ? { ...drawing, nodes } : drawing
}

export const createRetryNode = (input: {
  readonly id?: string
  readonly x: number
  readonly y: number
}): WorkflowNode => ({
  id: input.id ?? crypto.randomUUID(),
  name: 'Retry',
  position: { x: input.x, y: input.y },
  inputs: [
    blankPort(crypto.randomUUID(), RETRY_RETRY_PORT),
    blankPort(crypto.randomUUID(), RETRY_INPUT_PORT),
  ],
  outputs: [blankPort(crypto.randomUUID(), RETRY_OUTPUT_PORT)],
  definition: {
    style: RETRY_STYLE,
    spec: buildRetrySpec({ maxRetries: 3 }),
  },
})

export const createGateNode = (input: {
  readonly id?: string
  readonly x: number
  readonly y: number
}): WorkflowNode => ({
  id: input.id ?? crypto.randomUUID(),
  name: 'Gate',
  position: { x: input.x, y: input.y },
  inputs: [blankPort(crypto.randomUUID(), 'in')],
  outputs: [
    blankPort(crypto.randomUUID(), 'approved'),
    blankPort(crypto.randomUUID(), 'rework'),
  ],
  definition: {
    style: GATE_STYLE,
    spec: buildGateSpec({
      body: `export async function handler({ inputs }) {
  // Return { ready: false } to wait; { ready: true, outputs: { ... } } to continue.
  return { ready: false }
}
`,
    }),
  },
})

/** A fresh definition for the style; only harness nodes carry skills. */
export const definitionForStyle = (style: string): NodeDefinition => {
  if (style === 'harness') {
    return {
      style: 'harness',
      spec: buildHarnessSpec({ primarySkill: null, skills: [] }),
    }
  }
  if (style === GATE_STYLE) {
    return {
      style: GATE_STYLE,
      spec: buildGateSpec({
        body: `export async function handler({ inputs }) {
  return { ready: false }
}
`,
      }),
    }
  }
  if (style === RETRY_STYLE) {
    return {
      style: RETRY_STYLE,
      spec: buildRetrySpec({ maxRetries: 3 }),
    }
  }
  return {
    style: 'script',
    spec: buildScriptSpec({ image: ORCHESTRAION_NODE_IMAGE, body: '' }),
  }
}

const serializeSkills = (skills: readonly SkillRef[]): readonly SkillRef[] | null => {
  const normalized = skills.flatMap((skill) => {
    if (skill.capabilityId === '') {
      return []
    }
    return [
      {
        capabilityId: skill.capabilityId,
        ...(skill.skillVersionId ? { skillVersionId: skill.skillVersionId } : {}),
      },
    ]
  })
  return normalized.length === 0 ? null : normalized
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  value !== null && typeof value === 'object' && !Array.isArray(value)
