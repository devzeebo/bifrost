export type WebhookTargetKind = 'workflow' | 'delegate-workflow'

export type WebhookRule = {
  readonly id: string
  readonly event: string
  readonly owner: string | null
  readonly repo: string | null
  readonly targetKind: WebhookTargetKind
  readonly workflowId: string
  readonly data: Record<string, unknown>
  readonly payloadField: string
  readonly actions: readonly string[]
}

export type WebhookRuleDraft = {
  readonly event: string
  readonly owner: string
  readonly repo: string
  readonly targetKind: WebhookTargetKind
  readonly workflowId: string
  readonly data: Record<string, unknown>
  readonly payloadField: string
  readonly actions: readonly string[]
}
