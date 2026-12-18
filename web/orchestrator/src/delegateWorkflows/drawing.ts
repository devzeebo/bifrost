import {
  blankPort,
  type DrawingOperations,
  EXECUTE_WORKFLOW_STYLE,
  findPortOwner,
  isExecuteWorkflowNode,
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
 * Keeps one unbound input on every execute-workflow and output node so another branch (including a
 * cycle back-edge) can always connect, and inherits each connected input's type from its feeder.
 */
export const normalizeDelegateDrawing = (drawing: WorkflowDrawing): WorkflowDrawing => {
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
    if (!isExecuteWorkflowNode(node) && !isWorkflowOutputNode(node)) {
      return node
    }
    let inputs = node.inputs.map((port) => {
      const feeder = feeders.get(port.id)
      const schema = (feeder !== undefined ? outputSchemas.get(feeder) : undefined) ?? 'unknown'
      return schema === port.schema ? port : { ...port, schema }
    })
    if (inputs.every((port) => feeders.has(port.id))) {
      inputs = [...inputs, blankPort(crypto.randomUUID(), nextUniquePortName(DELEGATE_INPUT_PORT, inputs))]
    }
    if (inputs.length === node.inputs.length && inputs.every((port, index) => port === node.inputs[index])) {
      return node
    }
    changed = true
    return { ...node, inputs }
  })
  return changed ? { ...drawing, nodes } : drawing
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
  if (!node || !isExecuteWorkflowNode(node) || !node.inputs.some((port) => port.id === portId)) {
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
