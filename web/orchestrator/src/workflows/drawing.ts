import type {
  NodeDefinition,
  WorkflowConnection,
  WorkflowDrawing,
  WorkflowNode,
  WorkflowPort,
} from './types'

export const WORK_ITEM_INPUT_STYLE = 'work-item-input'

export const WORK_ITEM_OUTPUT_SCHEMA = {
  $id: 'bifrost://work-item-output',
  title: 'Work item',
  type: 'object',
} as const

export const WORK_ITEM_METADATA_WORKFLOW_ID_KEY = 'workflowId'

export const BIFROST_NODE_IMAGE = 'bifrost/node'

export const SCRIPT_IMAGES = [BIFROST_NODE_IMAGE] as const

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

export const createWorkItemInputNode = (input?: {
  readonly id?: string
  readonly outputPortId?: string
  readonly x?: number
  readonly y?: number
  readonly inputSchema?: unknown
}): WorkflowNode => ({
  id: input?.id ?? crypto.randomUUID(),
  name: 'Work item',
  position: { x: input?.x ?? 40, y: input?.y ?? 40 },
  inputs: [],
  outputs: [
    {
      id: input?.outputPortId ?? crypto.randomUUID(),
      name: 'work item',
      schema: { ...WORK_ITEM_OUTPUT_SCHEMA },
    },
  ],
  definition: {
    style: WORK_ITEM_INPUT_STYLE,
    spec: { inputSchema: input?.inputSchema ?? true },
  },
})

export const emptyDrawing = (id: string, name = 'Untitled workflow'): WorkflowDrawing => ({
  id,
  name,
  nodes: [createWorkItemInputNode()],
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
      spec: buildScriptSpec({ image: BIFROST_NODE_IMAGE, body: '' }),
    },
  }
}

export const blankPort = (id: string, name: string): WorkflowPort => ({
  id,
  name,
  schema: true,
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
  if (!node || isWorkItemInputNode(node)) {
    return drawing
  }
  const removedPorts = new Set([
    ...node.inputs.map((port) => port.id),
    ...node.outputs.map((port) => port.id),
  ])
  return {
    ...drawing,
    nodes: drawing.nodes.filter((candidate) => candidate.id !== nodeId),
    connections: drawing.connections.filter(
      (connection) =>
        !removedPorts.has(connection.inputPortId) &&
        !removedPorts.has(connection.outputPortId),
    ),
  }
}

export const removePort = (
  drawing: WorkflowDrawing,
  nodeId: string,
  portId: string,
): WorkflowDrawing => {
  const node = drawing.nodes.find((candidate) => candidate.id === nodeId)
  if (!node || isWorkItemInputNode(node)) {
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
  return {
    ...upsertNode(drawing, nextNode),
    connections: drawing.connections.filter(
      (connection) => connection.inputPortId !== portId && connection.outputPortId !== portId,
    ),
  }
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
  return {
    ...drawing,
    connections: [
      ...drawing.connections.filter((existing) => existing.inputPortId !== inputPortId),
      connection,
    ],
  }
}

export const removeConnection = (
  drawing: WorkflowDrawing,
  connectionId: string,
): WorkflowDrawing => ({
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
      : BIFROST_NODE_IMAGE
  const body = record && typeof record.body === 'string' ? record.body : ''
  return { image, body }
}

export const buildScriptSpec = (fields: {
  readonly image: string
  readonly body: string
}): Record<string, unknown> => ({
  image: fields.image || BIFROST_NODE_IMAGE,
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

/** A fresh definition for the style; only harness nodes carry skills. */
export const definitionForStyle = (style: string): NodeDefinition => {
  if (style === 'harness') {
    return {
      style: 'harness',
      spec: buildHarnessSpec({ primarySkill: null, skills: [] }),
    }
  }
  return {
    style: 'script',
    spec: buildScriptSpec({ image: BIFROST_NODE_IMAGE, body: '' }),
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
