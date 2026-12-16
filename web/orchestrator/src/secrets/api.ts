import { parseSecretsPublicKey, sealSecret } from './envelope'
import type { SecretDetail, SecretSummary } from './types'

export class SecretsApiError extends Error {
  constructor(message: string) {
    super(message)
    this.name = 'SecretsApiError'
  }
}

export class SecretsNotFoundError extends SecretsApiError {
  constructor(message: string) {
    super(message)
    this.name = 'SecretsNotFoundError'
  }
}

export class SecretsValidationError extends SecretsApiError {
  constructor(message: string) {
    super(message)
    this.name = 'SecretsValidationError'
  }
}

export class SecretsConflictError extends SecretsApiError {
  constructor(message: string) {
    super(message)
    this.name = 'SecretsConflictError'
  }
}

export const listSecrets = async (
  options: { readonly projectId?: string } = {},
): Promise<readonly SecretSummary[]> =>
  parseSecretList(
    await query('/list-secrets', options.projectId === undefined ? {} : { projectId: options.projectId }),
  )

export const getSecret = async (id: string): Promise<SecretDetail> =>
  parseSecretDetail(await query(`/get-secret/${id}`))

export const createSecret = async (input: {
  readonly id: string
  readonly name: string
  readonly value: string
  readonly projectId?: string | null
}): Promise<void> => {
  const key = await getSecretsPublicKey()
  await command('/create-secret', {
    id: input.id,
    name: input.name,
    envelope: await sealSecret(key.publicKey, key.keyId, input.value, `create:${input.id}`),
    ...(input.projectId ? { projectId: input.projectId } : {}),
  })
}

export const renameSecret = async (id: string, name: string): Promise<void> => {
  await command('/rename-secret', { id, name })
}

export const setSecretValue = async (id: string, value: string): Promise<void> => {
  const key = await getSecretsPublicKey()
  await command('/set-secret-value', {
    id,
    envelope: await sealSecret(key.publicKey, key.keyId, value, `set:${id}`),
  })
}

const getSecretsPublicKey = async () =>
  parseSecretsPublicKey(await query('/get-secrets-public-key'))

export const deleteSecret = async (id: string): Promise<void> => {
  await command('/delete-secret', { id })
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

const toError = async (response: Response): Promise<SecretsApiError> => {
  const detail = await readErrorDetail(response)
  if (response.status === 400) {
    return new SecretsValidationError(detail)
  }
  if (response.status === 404) {
    return new SecretsNotFoundError(detail)
  }
  if (response.status === 409) {
    return new SecretsConflictError(detail)
  }
  return new SecretsApiError(detail)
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
  return `Secrets returned ${response.status}`
}

export const parseSecretList = (value: unknown): readonly SecretSummary[] => {
  if (!isRecord(value) || !Array.isArray(value['items'])) {
    throw new SecretsApiError('Secret list response was invalid')
  }
  return value['items'].map(parseSecret)
}

export const parseSecretDetail = (value: unknown): SecretDetail => parseSecret(value)

const parseSecret = (value: unknown): SecretSummary => {
  if (!isRecord(value) || typeof value['id'] !== 'string' || typeof value['name'] !== 'string') {
    throw new SecretsApiError('Secret was invalid')
  }
  return {
    id: value['id'],
    name: value['name'],
    projectId: typeof value['projectId'] === 'string' ? value['projectId'] : null,
    createdAt: typeof value['createdAt'] === 'string' ? value['createdAt'] : '',
    updatedAt: typeof value['updatedAt'] === 'string' ? value['updatedAt'] : '',
  }
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value)

/** Scope label for library rows. Global secrets apply unless a project override exists. */
export const secretScopeLabel = (secret: Pick<SecretSummary, 'projectId'>): string =>
  secret.projectId === null ? 'Global' : 'Project override'
