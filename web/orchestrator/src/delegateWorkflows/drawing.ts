import { normalizeTypeScript } from '@orchestraion/type-schema'
import {
  blankPort,
  type DrawingOperations,
  EXECUTE_WORKFLOW_STYLE,
  findPortOwner,
  GATE_STYLE,
  isExecuteWorkflowNode,
  isGateNode,
  isWorkflowOutputNode,
  isWorkItemInputNode,
  nextUniquePortName,
  upsertNode,
  WORK_ITEM_INPUT_STYLE,
  WORKFLOW_OUTPUT_STYLE,
} from '../workflows/drawing'
import type { WorkflowConnection, WorkflowDrawing, WorkflowNode } from '../workflows/types'

export const DELEGATE_INPUT_PORT = 'in'
export const DELEGATE_OUTPUT_PORT = 'out'
export const DELEGATE_WORK_ITEM_PORT = 'work item'

/** The work item handed to a sub-workflow: its data wrapped with an optional shared workspace. */
export const workItemSchema = (dataSchema: string): string =>
  `{ data: ${dataSchema}; workspace?: string }`

export type ExecuteWorkflowSpecFields = {
  readonly workflowId: string | null
  /** Routing hint shown to the LLM when this node is one of several candidates. */
  readonly description: string
  /** Input port id to transformer body. */
  readonly inputTransformers: Readonly<Record<string, string>>
  readonly outputTransformer: string
}

export const DEFAULT_INPUT_TRANSFORMER = `export function handler({ input, portName }) {
  // Return the work item for the target workflow: { data, workspace? }.
  return { data: input.data, workspace: input.workspace }
}
`

export const DEFAULT_OUTPUT_TRANSFORMER = `export function handler({ output, input, portName, workspace }) {
  // Shape the sub-workflow output into this node's value (often the next work item).
  return { data: output, workspace }
}
`

export type DelegateGateSpecFields = {
  readonly body: string
  /** Routing hint shown to the LLM when this gate is one of several candidates. */
  readonly description: string
  /** Seconds between script runs while the gate is not ready; null means the 1 second default. */
  readonly pollIntervalSeconds: number | null
}

export const MAX_DELEGATE_GATE_POLL_INTERVAL_SECONDS = 3600

export const DEFAULT_DELEGATE_GATE_BODY = `export async function handler({ inputs }) {
  // inputs is keyed by input port name. Return { ready: false } to keep waiting (re-run every
  // pollIntervalSeconds, default 1), or { ready: true } to continue.
  // Read secrets with: import { withSecret } from '/opt/orchestraion/secrets.mjs'
  // Set outputs.out to replace the forwarded value.
  // Add navigate: '<node name or id>' to pick the next node yourself, or
  // navigate: 'decide' with allowed: ['<name or id>', ...] to let the router choose among those.
  return { ready: true }
}
`

export const createDelegateWorkItemInputNode = (input?: {
  readonly id?: string
  readonly outputPortId?: string
  readonly inputSchema?: string
}): WorkflowNode => {
  const inputSchema = input?.inputSchema ?? 'unknown'
  return {
    id: input?.id ?? crypto.randomUUID(),
    name: 'Work item',
    position: { x: 40, y: 40 },
    inputs: [],
    outputs: [
      {
        id: input?.outputPortId ?? crypto.randomUUID(),
        name: DELEGATE_WORK_ITEM_PORT,
        schema: workItemSchema(inputSchema),
      },
    ],
    definition: { style: WORK_ITEM_INPUT_STYLE, spec: { inputSchema } },
  }
}

export const createDelegateOutputNode = (input?: { readonly id?: string }): WorkflowNode => ({
  id: input?.id ?? crypto.randomUUID(),
  name: 'Output',
  position: { x: 640, y: 40 },
  inputs: [blankPort(crypto.randomUUID(), DELEGATE_INPUT_PORT)],
  outputs: [],
  definition: { style: WORKFLOW_OUTPUT_STYLE, spec: null },
})

export const createExecuteWorkflowNode = (input: {
  readonly id?: string
  readonly x: number
  readonly y: number
}): WorkflowNode => ({
  id: input.id ?? crypto.randomUUID(),
  name: 'Execute workflow',
  position: { x: input.x, y: input.y },
  inputs: [blankPort(crypto.randomUUID(), DELEGATE_INPUT_PORT)],
  outputs: [blankPort(crypto.randomUUID(), DELEGATE_OUTPUT_PORT)],
  definition: {
    style: EXECUTE_WORKFLOW_STYLE,
    spec: buildExecuteWorkflowSpec({
      workflowId: null,
      description: '',
      inputTransformers: {},
      outputTransformer: '',
    }),
  },
})

export const createDelegateGateNode = (input: {
  readonly id?: string
  readonly x: number
  readonly y: number
}): WorkflowNode => ({
  id: input.id ?? crypto.randomUUID(),
  name: 'Gate',
  position: { x: input.x, y: input.y },
  inputs: [blankPort(crypto.randomUUID(), DELEGATE_INPUT_PORT)],
  outputs: [blankPort(crypto.randomUUID(), DELEGATE_OUTPUT_PORT)],
  definition: {
    style: GATE_STYLE,
    spec: buildDelegateGateSpec({
      body: DEFAULT_DELEGATE_GATE_BODY,
      description: '',
      pollIntervalSeconds: null,
    }),
  },
})

export const readDelegateGateSpec = (spec: unknown): DelegateGateSpecFields => {
  const record = isRecord(spec) ? spec : {}
  return {
    body: typeof record.body === 'string' ? record.body : '',
    description: typeof record.description === 'string' ? record.description : '',
    pollIntervalSeconds:
      typeof record.pollIntervalSeconds === 'number' ? record.pollIntervalSeconds : null,
  }
}

export const buildDelegateGateSpec = (fields: DelegateGateSpecFields): Record<string, unknown> => ({
  body: fields.body,
  ...(fields.description.trim() === '' ? {} : { description: fields.description }),
  ...(fields.pollIntervalSeconds === null ? {} : { pollIntervalSeconds: fields.pollIntervalSeconds }),
})

export const emptyDelegateDrawing = (id: string, name = 'Untitled delegate workflow'): WorkflowDrawing => ({
  id,
  name,
  nodes: [createDelegateWorkItemInputNode(), createDelegateOutputNode()],
  connections: [],
})

export const readExecuteWorkflowSpec = (spec: unknown): ExecuteWorkflowSpecFields => {
  const record = isRecord(spec) ? spec : {}
  const transformers = isRecord(record.inputTransformers) ? record.inputTransformers : {}
  return {
    workflowId:
      typeof record.workflowId === 'string' && record.workflowId !== '' ? record.workflowId : null,
    description: typeof record.description === 'string' ? record.description : '',
    inputTransformers: Object.fromEntries(
      Object.entries(transformers).flatMap(([portId, body]) =>
        typeof body === 'string' ? [[portId, body]] : [],
      ),
    ),
    outputTransformer: typeof record.outputTransformer === 'string' ? record.outputTransformer : '',
  }
}

/** Omits empty fields so a save round-trips without spurious changes. */
export const buildExecuteWorkflowSpec = (fields: ExecuteWorkflowSpecFields): Record<string, unknown> => {
  const spec: Record<string, unknown> = {}
  if (fields.workflowId !== null) {
    spec.workflowId = fields.workflowId
  }
  if (fields.description.trim() !== '') {
    spec.description = fields.description
  }
  const transformers = Object.entries(fields.inputTransformers).filter(([, body]) => body.trim() !== '')
  if (transformers.length > 0) {
    spec.inputTransformers = Object.fromEntries(transformers)
  }
  if (fields.outputTransformer.trim() !== '') {
    spec.outputTransformer = fields.outputTransformer
  }
  return spec
}

/** Input types of the node's connected ports, as the union the output transformer's `input` receives. */
export const connectedInputUnion = (
  node: WorkflowNode,
  connections: readonly WorkflowConnection[],
): string => {
  const connected = new Set(connections.map((connection) => connection.inputPortId))
  const schemas = [
    ...new Set(node.inputs.filter((port) => connected.has(port.id)).map((port) => port.schema)),
  ]
  if (schemas.length === 0) {
    return 'unknown'
  }
  return schemas.map((schema) => (schemas.length > 1 ? `(${schema})` : schema)).join(' | ')
}

/**
 * Keeps one unbound input on every execute-workflow, gate, and output node so another branch
 * (including a cycle back-edge) can always connect. Each connected input inherits its feeder's type,
 * and a gate's output is the union of its connected inputs; a gate cycle that never settles is unknown.
 */
export const normalizeDelegateDrawing = (drawing: WorkflowDrawing): WorkflowDrawing => {
  let nodes = drawing.nodes
  let settled = false
  for (let pass = 0; pass <= drawing.nodes.length && !settled; pass += 1) {
    const next = inheritDelegateSchemas(nodes, drawing.connections)
    settled = next === nodes
    nodes = next
  }
  if (!settled) {
    nodes = inheritDelegateSchemas(
      nodes.map((node) =>
        isGateNode(node)
          ? { ...node, outputs: node.outputs.map((port) => ({ ...port, schema: 'unknown' })) }
          : node,
      ),
      drawing.connections,
    )
  }
  const connected = new Set(drawing.connections.map((connection) => connection.inputPortId))
  nodes = nodes.map((node) =>
    takesDelegateInputs(node) && node.inputs.every((port) => connected.has(port.id))
      ? {
          ...node,
          inputs: [
            ...node.inputs,
            blankPort(crypto.randomUUID(), nextUniquePortName(DELEGATE_INPUT_PORT, node.inputs)),
          ],
        }
      : node,
  )
  return nodes.every((node, index) => node === drawing.nodes[index]) ? drawing : { ...drawing, nodes }
}

const takesDelegateInputs = (node: WorkflowNode): boolean =>
  isExecuteWorkflowNode(node) || isWorkflowOutputNode(node) || isGateNode(node)

/** One pass of type inheritance; returns the same array when nothing changed. */
const inheritDelegateSchemas = (
  nodes: readonly WorkflowNode[],
  connections: readonly WorkflowConnection[],
): readonly WorkflowNode[] => {
  const outputSchemas = new Map(nodes.flatMap((node) => node.outputs.map((port) => [port.id, port.schema])))
  const feeders = new Map(connections.map((connection) => [connection.inputPortId, connection.outputPortId]))
  let changed = false
  const next = nodes.map((node) => {
    if (!takesDelegateInputs(node)) {
      return node
    }
    const inputs = node.inputs.map((port) => {
      const feeder = feeders.get(port.id)
      const schema = (feeder !== undefined ? outputSchemas.get(feeder) : undefined) ?? 'unknown'
      return schema === port.schema ? port : { ...port, schema }
    })
    const inputsChanged = inputs.some((port, index) => port !== node.inputs[index])
    let outputs = node.outputs
    if (isGateNode(node) && outputs[0]) {
      const schema = normalizedSchema(connectedInputUnion({ ...node, inputs }, connections))
      if (schema !== outputs[0].schema) {
        outputs = [{ ...outputs[0], schema }, ...outputs.slice(1)]
      }
    }
    if (!inputsChanged && outputs === node.outputs) {
      return node
    }
    changed = true
    return { ...node, inputs, outputs }
  })
  return changed ? next : nodes
}

const normalizedSchema = (schema: string): string => {
  try {
    return normalizeTypeScript(schema)
  } catch {
    return schema
  }
}

const removeDelegateNode = (drawing: WorkflowDrawing, nodeId: string): WorkflowDrawing => {
  const node = drawing.nodes.find((candidate) => candidate.id === nodeId)
  if (!node || isWorkItemInputNode(node) || isWorkflowOutputNode(node)) {
    return drawing
  }
  const removedPorts = new Set([...node.inputs, ...node.outputs].map((port) => port.id))
  return normalizeDelegateDrawing({
    ...drawing,
    nodes: drawing.nodes.filter((candidate) => candidate.id !== nodeId),
    connections: drawing.connections.filter(
      (connection) =>
        !removedPorts.has(connection.inputPortId) && !removedPorts.has(connection.outputPortId),
    ),
  })
}

const removeDelegatePort = (
  drawing: WorkflowDrawing,
  nodeId: string,
  portId: string,
): WorkflowDrawing => {
  const node = drawing.nodes.find((candidate) => candidate.id === nodeId)
  if (!node || !node.inputs.some((port) => port.id === portId)) {
    return drawing
  }
  if (isGateNode(node)) {
    return normalizeDelegateDrawing({
      ...upsertNode(drawing, { ...node, inputs: node.inputs.filter((port) => port.id !== portId) }),
      connections: drawing.connections.filter((connection) => connection.inputPortId !== portId),
    })
  }
  if (!isExecuteWorkflowNode(node)) {
    return drawing
  }
  const fields = readExecuteWorkflowSpec(node.definition?.spec)
  const inputTransformers = Object.fromEntries(
    Object.entries(fields.inputTransformers).filter(([id]) => id !== portId),
  )
  return normalizeDelegateDrawing({
    ...upsertNode(drawing, {
      ...node,
      inputs: node.inputs.filter((port) => port.id !== portId),
      definition: {
        style: EXECUTE_WORKFLOW_STYLE,
        spec: buildExecuteWorkflowSpec({ ...fields, inputTransformers }),
      },
    }),
    connections: drawing.connections.filter((connection) => connection.inputPortId !== portId),
  })
}

const addDelegateConnection = (
  drawing: WorkflowDrawing,
  outputPortId: string,
  inputPortId: string,
): WorkflowDrawing => {
  const outputOwner = findPortOwner(drawing, outputPortId)
  const inputOwner = findPortOwner(drawing, inputPortId)
  if (
    !outputOwner ||
    !inputOwner ||
    outputOwner.kind !== 'output' ||
    inputOwner.kind !== 'input' ||
    drawing.connections.some(
      (connection) =>
        connection.outputPortId === outputPortId && connection.inputPortId === inputPortId,
    )
  ) {
    return drawing
  }
  return normalizeDelegateDrawing({
    ...drawing,
    connections: [
      ...drawing.connections.filter((existing) => existing.inputPortId !== inputPortId),
      { id: crypto.randomUUID(), outputPortId, inputPortId },
    ],
  })
}

export const delegateDrawingOperations: DrawingOperations = {
  upsertNode: (drawing, node) => normalizeDelegateDrawing(upsertNode(drawing, node)),
  removeNode: removeDelegateNode,
  removePort: removeDelegatePort,
  addConnection: addDelegateConnection,
  removeConnection: (drawing, connectionId) =>
    normalizeDelegateDrawing({
      ...drawing,
      connections: drawing.connections.filter((connection) => connection.id !== connectionId),
    }),
}

export type SubWorkflowShape = {
  readonly id: string
  readonly name: string
  readonly inputSchema: string
  readonly outputSchema: string
}

/** The types an execute-workflow node sees: the work item input type and the output node's inherited type. */
export const readSubWorkflowShape = (workflow: WorkflowDrawing): SubWorkflowShape => {
  const entry = workflow.nodes.find(isWorkItemInputNode)
  const spec = isRecord(entry?.definition?.spec) ? entry.definition.spec : {}
  const exit = workflow.nodes.find(isWorkflowOutputNode)
  return {
    id: workflow.id,
    name: workflow.name,
    inputSchema:
      typeof spec.inputSchema === 'string' && spec.inputSchema.trim() !== '' ? spec.inputSchema : 'unknown',
    outputSchema: exit?.inputs[0]?.schema ?? 'unknown',
  }
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  value !== null && typeof value === 'object' && !Array.isArray(value)
