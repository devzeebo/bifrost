export type TrackedWorkItemStatus =
  | 'pending'
  | 'claimed'
  | 'running'
  | 'executing'
  | 'needs-attention'
  | 'succeeded'
  | 'failed'
  | 'canceled'

export type TrackedWorkItem = {
  readonly id: string
  readonly status: TrackedWorkItemStatus
  readonly holderId: string | null
}

export type WorkItemWaitingGate = {
  readonly workItemId: string
  readonly workItemTitle: string | null
  readonly gateNodeId: string
  readonly gateName: string
  readonly stoppedAt: string
}

export type WorkItemStep = {
  readonly index: number
  readonly name: string
}

/** Board listing of a tracked work item with operator-facing signals. */
export type WorkItemSummary = TrackedWorkItem & {
  readonly title: string | null
  readonly subtitle: string | null
  readonly statusChangedAt: string | null
  readonly currentStep: WorkItemStep | null
  readonly waitingGates: readonly WorkItemWaitingGate[]
}

export type RunOutcome = 'succeeded' | 'failed' | 'abandoned'

export type WorkItemRun = {
  readonly id: string
  readonly workItemId: string
  readonly position: number
  readonly createdAt: string
  readonly outcome: RunOutcome | null
  readonly outcomeReason: string | null
}

export type RunExecutionLogs = {
  readonly style: string | null
  readonly exitCode: number | null
  readonly stdout: string
  readonly stderr: string
  readonly transcript: string | null
  readonly transcriptTruncated: boolean
}

export type WorkItemRunDetail = WorkItemRun & {
  readonly data: unknown
  readonly metadata: Readonly<Record<string, unknown>>
  readonly execution: RunExecutionLogs | null
}

export const isActiveStatus = (
  status: TrackedWorkItemStatus,
): status is 'pending' | 'claimed' | 'running' | 'executing' | 'needs-attention' =>
  status === 'pending' ||
  status === 'claimed' ||
  status === 'running' ||
  status === 'executing' ||
  status === 'needs-attention'

export const isHeldStatus = (
  status: TrackedWorkItemStatus,
): status is 'claimed' | 'running' => status === 'claimed' || status === 'running'
