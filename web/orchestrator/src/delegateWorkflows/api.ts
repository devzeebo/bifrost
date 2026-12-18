import { createDrawingApi, postEmpty } from '../workflows/api'

export const delegateWorkflowApi = createDrawingApi('delegate-workflow', 'Delegate workflows')

export type CreateAttachedDelegateWorkItemInput = {
  readonly workItemId: string
  readonly delegateWorkflowId: string
  readonly data: unknown
  /** Relative workspace exposed to the first input transformer as `input.workspace`. */
  readonly workspace?: string
  readonly status?: string
  readonly actor?: string
  readonly reason?: string
}

/** Creates the delegate root work item, tracks it, and starts routing. */
export const createAttachedDelegateWorkItem = (input: CreateAttachedDelegateWorkItemInput): Promise<void> =>
  postEmpty(
    '/create-attached-delegate-work-item',
    {
      workItemId: input.workItemId,
      delegateWorkflowId: input.delegateWorkflowId,
      data: input.data,
      ...(input.workspace ? { workspace: input.workspace } : {}),
      status: input.status ?? 'pending',
      actor: input.actor ?? 'orchestrator-ui',
      reason: input.reason ?? 'submitted from status',
    },
    'Delegate workflows',
  )
