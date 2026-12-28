import type {
  TrackedWorkItem,
  TrackedWorkItemStatus,
  WorkItemRun,
  WorkItemRunDetail,
  WorkItemStep,
  WorkItemSummary,
  WorkItemWaitingGate,
  RunExecutionLogs,
  RunOutcome,
} from './types'

export class TrackedWorkItemError extends Error {
  readonly status: number | undefined

  constructor(message: string, status?: number) {
    super(message)
    this.name = 'TrackedWorkItemError'
    this.status = status
  }
}

const statuses = new Set<TrackedWorkItemStatus>([
  'pending',
  'claimed',
  'running',
  'executing',
  'needs-attention',
  'succeeded',
  'failed',
  'canceled',
])

const outcomes = new Set<RunOutcome>(['succeeded', 'failed', 'abandoned'])

export const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null

export const parseTrackedWorkItem = (value: unknown): TrackedWorkItem => {
  if (!isRecord(value)) {
    throw new TrackedWorkItemError('Tracked work item was not an object')
  }
  const id = value['id']
  const status = value['status']
  const holderId = value['holderId']
  if (typeof id !== 'string' || typeof status !== 'string' || !statuses.has(status as TrackedWorkItemStatus)) {
    throw new TrackedWorkItemError('Tracked work item was incomplete')
  }
  if (holderId !== undefined && holderId !== null && typeof holderId !== 'string') {
    throw new TrackedWorkItemError('Tracked work item holder was invalid')
  }
  return {
    id,
    status: status as TrackedWorkItemStatus,
    holderId: typeof holderId === 'string' ? holderId : null,
  }
}

export const parseTrackedWorkItemList = (value: unknown): readonly TrackedWorkItem[] => {
  if (!isRecord(value)) {
    throw new TrackedWorkItemError('Tracked work item list was not an object')
  }
  const items = value['items']
  if (!Array.isArray(items)) {
    throw new TrackedWorkItemError('Tracked work item list was missing items')
  }
  return items.map(parseTrackedWorkItem)
}

const optionalString = (value: unknown): string | null =>
  typeof value === 'string' && value.length > 0 ? value : null

const parseWaitingGate = (value: unknown): WorkItemWaitingGate | null => {
  if (!isRecord(value)) {
    return null
  }
  const workItemId = value['workItemId']
  const gateNodeId = value['gateNodeId']
  const gateName = value['gateName']
  const stoppedAt = value['stoppedAt']
  if (
    typeof workItemId !== 'string' ||
    typeof gateNodeId !== 'string' ||
    typeof gateName !== 'string' ||
    typeof stoppedAt !== 'string'
  ) {
    return null
  }
  return {
    workItemId,
    workItemTitle: optionalString(value['workItemTitle']),
    gateNodeId,
    gateName,
    stoppedAt,
  }
}

const parseStep = (value: unknown): WorkItemStep | null => {
  if (!isRecord(value)) {
    return null
  }
  const index = value['index']
  const name = value['name']
  return typeof index === 'number' && typeof name === 'string' ? { index, name } : null
}

export const parseWorkItemSummary = (value: unknown): WorkItemSummary => {
  const item = parseTrackedWorkItem(value)
  const record = value as Record<string, unknown>
  const gates = record['waitingGates']
  return {
    ...item,
    title: optionalString(record['title']),
    subtitle: optionalString(record['subtitle']),
    statusChangedAt: optionalString(record['statusChangedAt']),
    currentStep: parseStep(record['currentStep']),
    waitingGates: Array.isArray(gates)
      ? gates.map(parseWaitingGate).filter((gate): gate is WorkItemWaitingGate => gate !== null)
      : [],
  }
}

export const parseWorkItemSummaryList = (value: unknown): readonly WorkItemSummary[] => {
  if (!isRecord(value)) {
    throw new TrackedWorkItemError('Tracked work item list was not an object')
  }
  const items = value['items']
  if (!Array.isArray(items)) {
    throw new TrackedWorkItemError('Tracked work item list was missing items')
  }
  return items.map(parseWorkItemSummary)
}

export const parseWorkItemRun = (value: unknown): WorkItemRun => {
  if (!isRecord(value)) {
    throw new TrackedWorkItemError('Run was not an object')
  }
  const id = value['id']
  const workItemId = value['workItemId']
  const position = value['position']
  const createdAt = value['createdAt']
  const outcome = value['outcome']
  const outcomeReason = value['outcomeReason']
  if (
    typeof id !== 'string' ||
    typeof workItemId !== 'string' ||
    typeof position !== 'number' ||
    typeof createdAt !== 'string'
  ) {
    throw new TrackedWorkItemError('Run was incomplete')
  }
  if (outcome !== undefined && outcome !== null) {
    if (typeof outcome !== 'string' || !outcomes.has(outcome as RunOutcome)) {
      throw new TrackedWorkItemError('Run outcome was invalid')
    }
  }
  if (
    outcomeReason !== undefined &&
    outcomeReason !== null &&
    typeof outcomeReason !== 'string'
  ) {
    throw new TrackedWorkItemError('Run outcome reason was invalid')
  }
  return {
    id,
    workItemId,
    position,
    createdAt,
    outcome: typeof outcome === 'string' ? (outcome as RunOutcome) : null,
    outcomeReason: typeof outcomeReason === 'string' ? outcomeReason : null,
  }
}

export const parseWorkItemRunDetail = (value: unknown): WorkItemRunDetail => {
  const run = parseWorkItemRun(value)
  if (!isRecord(value)) {
    throw new TrackedWorkItemError('Run detail was not an object')
  }
  const metadata =
    isRecord(value['metadata']) && !Array.isArray(value['metadata'])
      ? (value['metadata'] as Record<string, unknown>)
      : {}
  return {
    ...run,
    data: value['data'] ?? null,
    metadata,
    execution: parseExecutionLogs(value['data']),
  }
}

const parseExecutionLogs = (data: unknown): RunExecutionLogs | null => {
  if (!isRecord(data)) {
    return null
  }
  const execution = data['execution']
  if (!isRecord(execution)) {
    return null
  }
  const stdout = execution['stdout']
  const stderr = execution['stderr']
  const transcript = execution['transcript']
  const style = execution['style']
  const exitCode = execution['exitCode']
  const transcriptTruncated = execution['transcriptTruncated']
  return {
    style: typeof style === 'string' ? style : null,
    exitCode: typeof exitCode === 'number' ? exitCode : null,
    stdout: typeof stdout === 'string' ? stdout : '',
    stderr: typeof stderr === 'string' ? stderr : '',
    transcript: typeof transcript === 'string' ? transcript : null,
    transcriptTruncated: transcriptTruncated === true,
  }
}

export const parseWorkItemRunList = (value: unknown): readonly WorkItemRun[] => {
  if (!isRecord(value)) {
    throw new TrackedWorkItemError('Run list was not an object')
  }
  const items = value['items']
  if (!Array.isArray(items)) {
    throw new TrackedWorkItemError('Run list was missing items')
  }
  return items.map(parseWorkItemRun)
}
