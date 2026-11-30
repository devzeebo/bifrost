import { TrackedWorkItemError } from './parse'
import type { TrackedWorkItemStatus } from './types'

export type HideTrackedWorkItemInput = {
  readonly id: string
  readonly status: TrackedWorkItemStatus
  readonly reason?: string
}

export const hideTrackedWorkItem = async (input: HideTrackedWorkItemInput): Promise<void> => {
  const response = await fetch('/hide-tracked-work-item', {
    method: 'POST',
    headers: {
      accept: 'application/json',
      'content-type': 'application/json',
    },
    body: JSON.stringify({
      id: input.id,
      actor: 'orchestrator-ui',
      reason: input.reason ?? 'Hidden from orchestrator UI',
      expected: { status: input.status },
    }),
  })
  if (!response.ok) {
    throw new TrackedWorkItemError(`Orchestrator returned ${response.status}`)
  }
}
