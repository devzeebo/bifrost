import { createAttachedDelegateWorkItem } from '../delegateWorkflows/api'
import { createAttachedWorkItem } from '../workflows/createAttachedWorkItem'

export type SubmitWorkflowWorkItemInput = {
  readonly workflowId: string
  readonly data: unknown
  readonly workItemId?: string
  /** Delegate workflows route between whole workflows; plain workflows run nodes. */
  readonly kind?: 'workflow' | 'delegate-workflow'
}

export type SubmitWorkflowWorkItemResult = {
  readonly workItemId: string
}

export const submitWorkflowWorkItem = async (
  input: SubmitWorkflowWorkItemInput,
): Promise<SubmitWorkflowWorkItemResult> => {
  const workItemId = input.workItemId ?? crypto.randomUUID()
  if (input.kind === 'delegate-workflow') {
    await createAttachedDelegateWorkItem({
      workItemId,
      delegateWorkflowId: input.workflowId,
      data: input.data,
    })
    return { workItemId }
  }
  await createAttachedWorkItem({
    workItemId,
    workflowId: input.workflowId,
    data: input.data,
  })
  return { workItemId }
}
