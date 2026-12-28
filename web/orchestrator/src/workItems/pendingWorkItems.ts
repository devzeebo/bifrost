import { parseWorkItemSummaryList, TrackedWorkItemError } from './parse'
import type { WorkItemSummary } from './types'

export const fetchPendingWorkItems = async (): Promise<readonly WorkItemSummary[]> => {
  const response = await fetch('/list-pending-tracked-work-items', {
    method: 'QUERY',
    headers: {
      accept: 'application/json',
      'content-type': 'application/json',
    },
    body: '{}',
  })
  if (!response.ok) {
    throw new TrackedWorkItemError(`Orchestrator returned ${response.status}`)
  }
  return parseWorkItemSummaryList(await response.json())
}
