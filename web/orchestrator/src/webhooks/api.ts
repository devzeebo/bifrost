import type { WebhookRule, WebhookRuleDraft, WebhookTargetKind } from './types'

export class WebhooksApiError extends Error {
  constructor(message: string) {
    super(message)
    this.name = 'WebhooksApiError'
  }
}

export class WebhooksNotFoundError extends WebhooksApiError {
  constructor(message: string) {
    super(message)
    this.name = 'WebhooksNotFoundError'
  }
}

export class WebhooksValidationError extends WebhooksApiError {
  constructor(message: string) {
    super(message)
    this.name = 'WebhooksValidationError'
  }
}

export const listWebhookRules = async (): Promise<readonly WebhookRule[]> =>
  parseWebhookRuleList(await query('/list-webhook-rules'))

export const getWebhookRule = async (id: string): Promise<WebhookRule> =>
  parseWebhookRule(await query(`/get-webhook-rule/${id}`))

export const createWebhookRule = async (id: string, draft: WebhookRuleDraft): Promise<void> => {
  await command('/create-webhook-rule', toBody(id, draft))
}

export const saveWebhookRule = async (id: string, draft: WebhookRuleDraft): Promise<void> => {
  await command('/save-webhook-rule', toBody(id, draft))
}

export const deleteWebhookRule = async (id: string): Promise<void> => {
  await command('/delete-webhook-rule', { id })
}

export const parseWebhookRuleList = (value: unknown): readonly WebhookRule[] => {
  if (!isRecord(value) || !Array.isArray(value['items'])) {
    throw new WebhooksApiError('Webhook rule list response was invalid')
  }
  return value['items'].map(parseWebhookRule)
}

export const parseWebhookRule = (value: unknown): WebhookRule => {
  if (
    !isRecord(value) ||
    typeof value['id'] !== 'string' ||
    typeof value['event'] !== 'string' ||
    typeof value['targetKind'] !== 'string' ||
    typeof value['workflowId'] !== 'string' ||
    typeof value['payloadField'] !== 'string' ||
    !isRecord(value['data'])
  ) {
    throw new WebhooksApiError('Webhook rule was invalid')
  }
  const targetKind = parseTargetKind(value['targetKind'])
  return {
    id: value['id'],
    event: value['event'],
    owner: typeof value['owner'] === 'string' && value['owner'].trim() !== '' ? value['owner'] : null,
    repo: typeof value['repo'] === 'string' && value['repo'].trim() !== '' ? value['repo'] : null,
    targetKind,
    workflowId: value['workflowId'],
    data: value['data'],
    payloadField: value['payloadField'],
    actions: parseActions(value['actions']),
  }
}

export const parseActions = (value: unknown): readonly string[] => {
  if (value === undefined || value === null) {
    return []
  }
  if (!Array.isArray(value) || value.some((item) => typeof item !== 'string')) {
    throw new WebhooksApiError('Webhook rule actions were invalid')
  }
  return value.map((item) => item.trim()).filter((item) => item !== '')
}

export const splitActions = (value: string): readonly string[] =>
  value
    .split(',')
    .map((item) => item.trim())
    .filter((item) => item !== '')

export const ruleFilterLabel = (rule: Pick<WebhookRule, 'owner' | 'repo'>): string => {
  if (rule.owner && rule.repo) {
    return `${rule.owner}/${rule.repo}`
  }
  if (rule.owner) {
    return rule.owner
  }
  if (rule.repo) {
    return rule.repo
  }
  return 'Any repository'
}

const toBody = (id: string, draft: WebhookRuleDraft) => ({
  id,
  event: draft.event,
  owner: draft.owner.trim() === '' ? null : draft.owner.trim(),
  repo: draft.repo.trim() === '' ? null : draft.repo.trim(),
  targetKind: draft.targetKind,
  workflowId: draft.workflowId,
  data: omitPayloadField(draft.data, draft.payloadField),
  payloadField: draft.payloadField,
  actions: draft.actions,
})

export const omitPayloadField = (
  data: Record<string, unknown>,
  payloadField: string,
): Record<string, unknown> => {
  const field = payloadField.trim()
  if (field === '' || !(field in data)) {
    return data
  }
  const next = { ...data }
  delete next[field]
  return next
}

const parseTargetKind = (value: string): WebhookTargetKind => {
  if (value === 'workflow' || value === 'delegate-workflow') {
    return value
  }
  throw new WebhooksApiError('Webhook rule target kind was invalid')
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

const toError = async (response: Response): Promise<WebhooksApiError> => {
  const detail = await readErrorDetail(response)
  if (response.status === 400) {
    return new WebhooksValidationError(detail)
  }
  if (response.status === 404) {
    return new WebhooksNotFoundError(detail)
  }
  return new WebhooksApiError(detail)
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
  return `GitHub returned ${response.status}`
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value)
