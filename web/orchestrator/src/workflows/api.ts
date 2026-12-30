import { coerceToTypeScript } from '@orchestraion/type-schema'

import type {
  WorkflowConnection,
  WorkflowDetail,
  WorkflowDrawing,
  WorkflowNode,
  WorkflowPort,
  WorkflowSource,
  WorkflowSourceInput,
  WorkflowSummary,
  WorkflowVersionList,
} from './types'

export class WorkflowApiError extends Error {
  constructor(message: string) {
    super(message)
    this.name = 'WorkflowApiError'
  }
}

export class WorkflowNotFoundError extends WorkflowApiError {
  constructor(message: string) {
    super(message)
    this.name = 'WorkflowNotFoundError'
  }
}

export class WorkflowValidationError extends WorkflowApiError {
  constructor(message: string) {
    super(message)
    this.name = 'WorkflowValidationError'
  }
}

export class WorkflowConflictError extends WorkflowApiError {
  constructor(message: string) {
    super(message)
    this.name = 'WorkflowConflictError'
  }
}

/** Authoring endpoints shared by workflows and delegate workflows (`/get-<noun>`, `/save-<noun>`, …). */
export type DrawingApi = {
  readonly list: () => Promise<readonly WorkflowSummary[]>
  /**
   * Loads a version. Without a ref the published version is returned (head when nothing is
   * published); the editor passes `head` to work on the latest commit.
   */
  readonly get: (id: string, ref?: string) => Promise<WorkflowDetail>
  readonly create: (drawing: WorkflowDrawing, source: WorkflowSourceInput) => Promise<void>
  /** Registers a definition that already exists in a repository. */
  readonly register: (input: { readonly id: string; readonly source: WorkflowSourceInput }) => Promise<void>
  readonly listVersions: (id: string) => Promise<WorkflowVersionList>
  readonly publish: (id: string, versionId: string) => Promise<void>
  /** Records commits made to the ref outside OrchestrAIon as new unpublished versions. */
  readonly sync: (id: string) => Promise<void>
  readonly save: (input: {
    readonly drawing: WorkflowDrawing
    readonly expectedVersion: number
    readonly overwrite?: boolean
  }) => Promise<void>
  readonly remove: (id: string) => Promise<void>
}

export const createDrawingApi = (noun: string, service: string): DrawingApi => {
  const query = async <T>(path: string, parse: (value: unknown) => T): Promise<T> => {
    const response = await fetch(path, {
      method: 'QUERY',
      headers: {
        accept: 'application/json',
        'content-type': 'application/json',
      },
      body: '{}',
    })
    if (response.status === 404) {
      throw new WorkflowNotFoundError(await readErrorDetail(response, service))
    }
    if (!response.ok) {
      throw new WorkflowApiError(await readErrorDetail(response, service))
    }
    return parse(await response.json())
  }
  const post = (path: string, body: unknown) => postEmpty(path, body, service)

  return {
    list: () => query(`/list-${noun}s`, parseWorkflowList),
    get: (id, ref) =>
      query(
        ref === undefined ? `/get-${noun}/${id}` : `/get-${noun}/${id}/${encodeURIComponent(ref)}`,
        parseWorkflowDetail,
      ),
    create: (drawing, source) => post(`/create-${noun}`, { ...serializeDrawing(drawing), source }),
    register: (input) => post(`/create-${noun}`, { id: input.id, source: input.source }),
    listVersions: (id) => query(`/list-${noun}-versions/${id}`, parseWorkflowVersionList),
    publish: (id, versionId) => post(`/publish-${noun}-version`, { id, versionId }),
    sync: (id) => post(`/sync-${noun}`, { id }),
    save: (input) =>
      post(`/save-${noun}`, {
        ...serializeDrawing(input.drawing),
        expectedVersion: input.expectedVersion,
        overwrite: input.overwrite ?? false,
      }),
    remove: (id) => post(`/delete-${noun}`, { id }),
  }
}

export const workflowApi = createDrawingApi('workflow', 'Workflows')

export const listWorkflows = workflowApi.list
export const getWorkflow = workflowApi.get
export const createWorkflow = workflowApi.create
export const registerWorkflowFromRepository = workflowApi.register
export const listWorkflowVersions = workflowApi.listVersions
export const publishWorkflowVersion = workflowApi.publish
export const syncWorkflow = workflowApi.sync
export const saveWorkflow = workflowApi.save
export const deleteWorkflow = workflowApi.remove

export const serializeDrawing = (drawing: WorkflowDrawing) => ({
  id: drawing.id,
  name: drawing.name,
  nodes: drawing.nodes.map(serializeNode),
  connections: drawing.connections.map((connection) => ({
    id: connection.id,
    outputPortId: connection.outputPortId,
    inputPortId: connection.inputPortId,
  })),
})

const serializeNode = (node: WorkflowNode) => ({
  id: node.id,
  name: node.name,
  position: { x: node.position.x, y: node.position.y },
  inputs: node.inputs.map(serializePort),
  outputs: node.outputs.map(serializePort),
  definition: node.definition
    ? { style: node.definition.style, spec: node.definition.spec }
    : null,
})

const serializePort = (port: WorkflowPort) => ({
  id: port.id,
  name: port.name,
  schema: port.schema,
})

export const postEmpty = async (path: string, body: unknown, service = 'Workflows'): Promise<void> => {
  const response = await fetch(path, {
    method: 'POST',
    headers: {
      accept: 'application/json',
      'content-type': 'application/json',
    },
    body: JSON.stringify(body),
  })
  if (response.ok) {
    return
  }
  const detail = await readErrorDetail(response, service)
  if (response.status === 400) {
    throw new WorkflowValidationError(detail)
  }
  if (response.status === 404) {
    throw new WorkflowNotFoundError(detail)
  }
  if (response.status === 409) {
    throw new WorkflowConflictError(detail)
  }
  throw new WorkflowApiError(detail)
}

export const readErrorDetail = async (response: Response, service = 'Workflows'): Promise<string> => {
  try {
    const body: unknown = await response.json()
    if (isRecord(body) && typeof body['detail'] === 'string' && body['detail'].trim() !== '') {
      return body['detail']
    }
  } catch {
    // Fall through when the body is not ProblemDetails JSON.
  }
  return `${service} returned ${response.status}`
}

export const parseWorkflowList = (value: unknown): readonly WorkflowSummary[] => {
  if (!isRecord(value) || !Array.isArray(value['items'])) {
    throw new WorkflowApiError('Workflow list response was invalid')
  }
  return value['items'].map((item) => {
    if (!isRecord(item) || typeof item['id'] !== 'string' || typeof item['name'] !== 'string') {
      throw new WorkflowApiError('Workflow list item was invalid')
    }
    const headVersion = item['headVersion']
    const publishedVersion = item['publishedVersion']
    return {
      id: item['id'],
      name: item['name'],
      source: parseSource(item['source']),
      headVersion: isFiniteNumber(headVersion) ? headVersion : null,
      publishedVersion: isFiniteNumber(publishedVersion) ? publishedVersion : null,
      hasUnpublishedChanges: item['hasUnpublishedChanges'] === true,
    }
  })
}

export const parseWorkflowVersionList = (value: unknown): WorkflowVersionList => {
  if (!isRecord(value) || !Array.isArray(value['items'])) {
    throw new WorkflowApiError('Workflow versions response was invalid')
  }
  return {
    source: parseSource(value['source']),
    items: value['items'].map((item) => {
      if (
        !isRecord(item) ||
        typeof item['versionId'] !== 'string' ||
        !isFiniteNumber(item['version']) ||
        typeof item['commitSha'] !== 'string' ||
        typeof item['name'] !== 'string' ||
        typeof item['message'] !== 'string' ||
        typeof item['author'] !== 'string' ||
        typeof item['committedAt'] !== 'string'
      ) {
        throw new WorkflowApiError('Workflow version was invalid')
      }
      return {
        versionId: item['versionId'],
        version: item['version'],
        commitSha: item['commitSha'],
        name: item['name'],
        message: item['message'],
        author: item['author'],
        committedAt: item['committedAt'],
        isPublished: item['isPublished'] === true,
        isHead: item['isHead'] === true,
      }
    }),
  }
}

const parseSource = (value: unknown): WorkflowSource => {
  if (!isRecord(value) || typeof value['repository'] !== 'string') {
    throw new WorkflowApiError('Workflow source was invalid')
  }
  return {
    repository: value['repository'],
    repositoryId: typeof value['repositoryId'] === 'string' ? value['repositoryId'] : null,
    subpath: typeof value['subpath'] === 'string' ? value['subpath'] : '',
    ref: typeof value['ref'] === 'string' ? value['ref'] : 'main',
  }
}

export const parseWorkflowDetail = (value: unknown): WorkflowDetail => {
  if (!isRecord(value)) {
    throw new WorkflowApiError('Workflow response was invalid')
  }
  const id = value['id']
  const name = value['name']
  const version = value['version']
  if (typeof id !== 'string' || typeof name !== 'string' || !isFiniteNumber(version)) {
    throw new WorkflowApiError('Workflow response was invalid')
  }
  return {
    id,
    name,
    version,
    nodes: parseNodes(value['nodes']),
    connections: parseConnections(value['connections']),
    commitSha: typeof value['commitSha'] === 'string' ? value['commitSha'] : null,
    isPublished: value['isPublished'] === true,
    source: parseSource(value['source']),
  }
}

const parseNodes = (value: unknown): readonly WorkflowNode[] => {
  if (!Array.isArray(value)) {
    throw new WorkflowApiError('Workflow nodes were invalid')
  }
  return value.map((node) => {
    if (!isRecord(node)) {
      throw new WorkflowApiError('Workflow node was invalid')
    }
    const id = node['id']
    const name = node['name']
    const position = node['position']
    if (
      typeof id !== 'string' ||
      typeof name !== 'string' ||
      !isRecord(position) ||
      !isFiniteNumber(position['x']) ||
      !isFiniteNumber(position['y'])
    ) {
      throw new WorkflowApiError('Workflow node was invalid')
    }
    return {
      id,
      name,
      position: { x: position['x'], y: position['y'] },
      inputs: parsePorts(node['inputs']),
      outputs: parsePorts(node['outputs']),
      definition: parseDefinition(node['definition']),
    }
  })
}

const parsePorts = (value: unknown): readonly WorkflowPort[] => {
  if (!Array.isArray(value)) {
    throw new WorkflowApiError('Workflow ports were invalid')
  }
  return value.map((port) => {
    if (!isRecord(port) || typeof port['id'] !== 'string' || typeof port['name'] !== 'string') {
      throw new WorkflowApiError('Workflow port was invalid')
    }
    if (!('schema' in port)) {
      throw new WorkflowApiError('Workflow port was invalid')
    }
    let schema: string
    try {
      schema = coerceToTypeScript(port['schema'])
    } catch {
      throw new WorkflowApiError('Workflow port schema was invalid')
    }
    return {
      id: port['id'],
      name: port['name'],
      schema,
    }
  })
}

const parseDefinition = (value: unknown): WorkflowNode['definition'] => {
  if (value === null || value === undefined) {
    return null
  }
  if (!isRecord(value)) {
    throw new WorkflowApiError('Workflow definition was invalid')
  }
  const style = value['style']
  if (style !== null && style !== undefined && typeof style !== 'string') {
    throw new WorkflowApiError('Workflow definition was invalid')
  }
  return {
    style: typeof style === 'string' ? style : null,
    spec: value['spec'] ?? null,
  }
}

const parseConnections = (value: unknown): readonly WorkflowConnection[] => {
  if (!Array.isArray(value)) {
    throw new WorkflowApiError('Workflow connections were invalid')
  }
  return value.map((connection) => {
    if (
      !isRecord(connection) ||
      typeof connection['id'] !== 'string' ||
      typeof connection['outputPortId'] !== 'string' ||
      typeof connection['inputPortId'] !== 'string'
    ) {
      throw new WorkflowApiError('Workflow connection was invalid')
    }
    return {
      id: connection['id'],
      outputPortId: connection['outputPortId'],
      inputPortId: connection['inputPortId'],
    }
  })
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value)

const isFiniteNumber = (value: unknown): value is number =>
  typeof value === 'number' && Number.isFinite(value)
