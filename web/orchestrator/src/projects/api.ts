import type {
  ProjectDetail,
  ProjectSummary,
  RepositoryDetail,
  RepositoryInput,
  RepositorySummary,
} from './types'

export class ProjectsApiError extends Error {
  constructor(message: string) {
    super(message)
    this.name = 'ProjectsApiError'
  }
}

export class ProjectsNotFoundError extends ProjectsApiError {
  constructor(message: string) {
    super(message)
    this.name = 'ProjectsNotFoundError'
  }
}

export class ProjectsValidationError extends ProjectsApiError {
  constructor(message: string) {
    super(message)
    this.name = 'ProjectsValidationError'
  }
}

export class ProjectsConflictError extends ProjectsApiError {
  constructor(message: string) {
    super(message)
    this.name = 'ProjectsConflictError'
  }
}

export const listProjects = async (
  options: { readonly includeArchived?: boolean } = {},
): Promise<readonly ProjectSummary[]> =>
  parseProjectList(await query('/list-projects', { includeArchived: options.includeArchived === true }))

export const getProject = async (id: string): Promise<ProjectDetail> =>
  parseProjectDetail(await query(`/get-project/${id}`))

export const createProject = async (input: {
  readonly id: string
  readonly name: string
  readonly description: string
}): Promise<void> => {
  await command('/create-project', input)
}

export const renameProject = async (id: string, name: string): Promise<void> => {
  await command('/rename-project', { id, name })
}

export const changeProjectDescription = async (id: string, description: string): Promise<void> => {
  await command('/change-project-description', { id, description })
}

export const archiveProject = async (id: string): Promise<void> => {
  await command('/archive-project', { id })
}

export const restoreProject = async (id: string): Promise<void> => {
  await command('/restore-project', { id })
}

export const linkRepository = async (projectId: string, repositoryId: string): Promise<void> => {
  await command('/link-repository', { projectId, repositoryId })
}

export const unlinkRepository = async (projectId: string, repositoryId: string): Promise<void> => {
  await command('/unlink-repository', { projectId, repositoryId })
}

export const listRepositories = async (): Promise<readonly RepositorySummary[]> =>
  parseRepositoryList(await query('/list-repositories'))

export const getRepository = async (id: string): Promise<RepositoryDetail> =>
  parseRepositoryDetail(await query(`/get-repository/${id}`))

export const registerRepository = async (
  id: string,
  input: RepositoryInput,
): Promise<void> => {
  await command('/register-repository', { id, ...input })
}

export const updateRepository = async (id: string, input: RepositoryInput): Promise<void> => {
  await command('/update-repository', { id, ...input })
}

export const removeRepository = async (id: string): Promise<void> => {
  await command('/remove-repository', { id })
}

const query = async (path: string, body: unknown = {}): Promise<unknown> => {
  const response = await fetch(path, {
    method: 'QUERY',
    headers: {
      accept: 'application/json',
      'content-type': 'application/json',
    },
    body: JSON.stringify(body),
  })
  if (!response.ok) {
    throw await toError(response)
  }
  return response.json()
}

const command = async (path: string, body: unknown): Promise<void> => {
  const response = await fetch(path, {
    method: 'POST',
    headers: {
      accept: 'application/json',
      'content-type': 'application/json',
    },
    body: JSON.stringify(body),
  })
  if (!response.ok) {
    throw await toError(response)
  }
}

const toError = async (response: Response): Promise<ProjectsApiError> => {
  const detail = await readErrorDetail(response)
  if (response.status === 400) {
    return new ProjectsValidationError(detail)
  }
  if (response.status === 404) {
    return new ProjectsNotFoundError(detail)
  }
  if (response.status === 409) {
    return new ProjectsConflictError(detail)
  }
  return new ProjectsApiError(detail)
}

const readErrorDetail = async (response: Response): Promise<string> => {
  try {
    const body: unknown = await response.json()
    if (isRecord(body) && typeof body['detail'] === 'string' && body['detail'].trim() !== '') {
      return body['detail']
    }
  } catch {
    // Fall through when the body is not ProblemDetails JSON.
  }
  return `Projects returned ${response.status}`
}

export const parseProjectList = (value: unknown): readonly ProjectSummary[] => {
  if (!isRecord(value) || !Array.isArray(value['items'])) {
    throw new ProjectsApiError('Project list response was invalid')
  }
  return value['items'].map((item) => {
    if (!isRecord(item) || typeof item['id'] !== 'string' || typeof item['name'] !== 'string') {
      throw new ProjectsApiError('Project list item was invalid')
    }
    return {
      id: item['id'],
      name: item['name'],
      description: typeof item['description'] === 'string' ? item['description'] : '',
      isArchived: item['isArchived'] === true,
      repositoryCount: typeof item['repositoryCount'] === 'number' ? item['repositoryCount'] : 0,
    }
  })
}

export const parseProjectDetail = (value: unknown): ProjectDetail => {
  if (!isRecord(value) || typeof value['id'] !== 'string' || typeof value['name'] !== 'string') {
    throw new ProjectsApiError('Project response was invalid')
  }
  return {
    id: value['id'],
    name: value['name'],
    description: typeof value['description'] === 'string' ? value['description'] : '',
    isArchived: value['isArchived'] === true,
    repositoryIds: parseIds(value['repositoryIds'], 'Project repositories were invalid'),
  }
}

export const parseRepositoryList = (value: unknown): readonly RepositorySummary[] => {
  if (!isRecord(value) || !Array.isArray(value['items'])) {
    throw new ProjectsApiError('Repository list response was invalid')
  }
  return value['items'].map(parseRepository)
}

export const parseRepositoryDetail = (value: unknown): RepositoryDetail => ({
  ...parseRepository(value),
  projectIds: parseIds(isRecord(value) ? value['projectIds'] : undefined, 'Repository projects were invalid'),
})

const parseRepository = (value: unknown): RepositorySummary => {
  if (
    !isRecord(value) ||
    typeof value['id'] !== 'string' ||
    typeof value['name'] !== 'string' ||
    typeof value['url'] !== 'string'
  ) {
    throw new ProjectsApiError('Repository was invalid')
  }
  return {
    id: value['id'],
    name: value['name'],
    url: value['url'],
    defaultBranch: typeof value['defaultBranch'] === 'string' ? value['defaultBranch'] : 'main',
  }
}

const parseIds = (value: unknown, message: string): readonly string[] => {
  if (value === undefined) {
    return []
  }
  if (!Array.isArray(value) || value.some((id) => typeof id !== 'string')) {
    throw new ProjectsApiError(message)
  }
  return value as readonly string[]
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value)
