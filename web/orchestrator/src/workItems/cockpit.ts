import type { WorkItemSummary } from './types'

export type CockpitSections = {
  readonly needsYou: readonly WorkItemSummary[]
  readonly failed: readonly WorkItemSummary[]
  readonly underWay: readonly WorkItemSummary[]
  readonly notStarted: readonly WorkItemSummary[]
  readonly finished: readonly WorkItemSummary[]
  readonly canceled: readonly WorkItemSummary[]
}

export const emptyCockpit: CockpitSections = {
  needsYou: [],
  failed: [],
  underWay: [],
  notStarted: [],
  finished: [],
  canceled: [],
}

export const isGated = (item: WorkItemSummary): boolean => item.waitingGates.length > 0

export const needsOperator = (item: WorkItemSummary): boolean =>
  item.status === 'needs-attention' || isGated(item)

/** When the item started waiting on a human: its earliest gate stop, else its last status change. */
export const waitingSince = (item: WorkItemSummary): string | null => {
  const stops = item.waitingGates.map((gate) => gate.stoppedAt).sort()
  return stops[0] ?? item.statusChangedAt
}

const timeOf = (at: string | null): number | null => {
  if (at === null) {
    return null
  }
  const parsed = Date.parse(at)
  return Number.isNaN(parsed) ? null : parsed
}

const byTime =
  (pick: (item: WorkItemSummary) => string | null, direction: 'oldest' | 'newest') =>
  (a: WorkItemSummary, b: WorkItemSummary): number => {
    const left = timeOf(pick(a))
    const right = timeOf(pick(b))
    if (left === null || right === null) {
      return left === right ? 0 : left === null ? 1 : -1
    }
    return direction === 'oldest' ? left - right : right - left
  }

const statusChangedAt = (item: WorkItemSummary): string | null => item.statusChangedAt

export const bucketCockpit = (
  pending: readonly WorkItemSummary[],
  active: readonly WorkItemSummary[],
  terminal: readonly WorkItemSummary[],
  hiddenIds: ReadonlySet<string>,
): CockpitSections => ({
  needsYou: active.filter(needsOperator).sort(byTime(waitingSince, 'oldest')),
  failed: terminal
    .filter((item) => item.status === 'failed')
    .sort(byTime(statusChangedAt, 'newest')),
  underWay: active.filter((item) => !needsOperator(item)),
  notStarted: [...pending].sort(byTime(statusChangedAt, 'oldest')),
  finished: terminal.filter((item) => item.status === 'succeeded' && !hiddenIds.has(item.id)),
  canceled: terminal.filter((item) => item.status === 'canceled'),
})

const minuteMs = 60_000
const hourMs = 60 * minuteMs
const dayMs = 24 * hourMs

/** Compact elapsed time, e.g. 12s, 4m, 3h, 2d. */
export const formatElapsed = (from: string | null, now: number): string | null => {
  const at = timeOf(from)
  if (at === null) {
    return null
  }
  const elapsed = Math.max(0, now - at)
  if (elapsed < minuteMs) {
    return `${Math.floor(elapsed / 1000)}s`
  }
  if (elapsed < hourMs) {
    return `${Math.floor(elapsed / minuteMs)}m`
  }
  if (elapsed < dayMs) {
    return `${Math.floor(elapsed / hourMs)}h`
  }
  return `${Math.floor(elapsed / dayMs)}d`
}
