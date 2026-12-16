import { useEffect, useState } from 'react'
import { pollIntervalMs } from '../status/freshness'
import { fetchActiveWorkItems } from './activeWorkItems'
import { hideTrackedWorkItem } from './hideTrackedWorkItem'
import { fetchPendingWorkItems } from './pendingWorkItems'
import { fetchTerminalWorkItems } from './terminalWorkItems'
import type { TrackedWorkItem } from './types'

export type WorkItemsBoardColumns = {
  readonly pending: readonly TrackedWorkItem[]
  readonly paused: readonly TrackedWorkItem[]
  readonly inProgress: readonly TrackedWorkItem[]
  readonly done: readonly TrackedWorkItem[]
  readonly failed: readonly TrackedWorkItem[]
  readonly canceled: readonly TrackedWorkItem[]
}

/** Terminal buckets whose items can be hidden from the board. */
export type HideBucket = 'done' | 'failed'

export type WorkItemsBoardState = WorkItemsBoardColumns & {
  readonly hideDone: (item: TrackedWorkItem) => Promise<void>
  readonly dismissFailed: () => Promise<void>
}

const emptyBoard: WorkItemsBoardColumns = {
  pending: [],
  paused: [],
  inProgress: [],
  done: [],
  failed: [],
  canceled: [],
}

const bucketBoard = (
  pending: readonly TrackedWorkItem[],
  active: readonly TrackedWorkItem[],
  terminal: readonly TrackedWorkItem[],
  hiddenIds: ReadonlySet<string>,
): WorkItemsBoardColumns => ({
  pending,
  paused: active.filter((item) => item.status === 'needs-attention'),
  inProgress: active.filter(
    (item) => item.status === 'claimed' || item.status === 'running' || item.status === 'executing',
  ),
  done: terminal.filter((item) => item.status === 'succeeded' && !hiddenIds.has(item.id)),
  failed: terminal.filter((item) => item.status === 'failed' && !hiddenIds.has(item.id)),
  canceled: terminal.filter((item) => item.status === 'canceled'),
})

const withoutItem = (
  columns: WorkItemsBoardColumns,
  bucket: HideBucket,
  id: string,
): WorkItemsBoardColumns =>
  bucket === 'done'
    ? { ...columns, done: columns.done.filter((entry) => entry.id !== id) }
    : { ...columns, failed: columns.failed.filter((entry) => entry.id !== id) }

const withItemRestored = (
  columns: WorkItemsBoardColumns,
  bucket: HideBucket,
  item: TrackedWorkItem,
): WorkItemsBoardColumns =>
  bucket === 'done'
    ? {
        ...columns,
        done: columns.done.some((entry) => entry.id === item.id)
          ? columns.done
          : [...columns.done, item],
      }
    : {
        ...columns,
        failed: columns.failed.some((entry) => entry.id === item.id)
          ? columns.failed
          : [...columns.failed, item],
      }

export const useWorkItemsBoard = (): WorkItemsBoardState => {
  const [board, setBoard] = useState<WorkItemsBoardColumns>(emptyBoard)
  const [hiddenIds, setHiddenIds] = useState<ReadonlySet<string>>(() => new Set())

  useEffect(() => {
    let cancelled = false

    const poll = async (): Promise<void> => {
      try {
        const [pending, active, terminal] = await Promise.all([
          fetchPendingWorkItems().catch(() => [] as readonly TrackedWorkItem[]),
          fetchActiveWorkItems().catch(() => [] as readonly TrackedWorkItem[]),
          fetchTerminalWorkItems().catch(() => [] as readonly TrackedWorkItem[]),
        ])
        if (cancelled) {
          return
        }
        setBoard(bucketBoard(pending, active, terminal, hiddenIds))
      } catch {
        if (cancelled) {
          return
        }
        setBoard(emptyBoard)
      }
    }

    void poll()
    const timer = setInterval(() => {
      void poll()
    }, pollIntervalMs)

    return () => {
      cancelled = true
      clearInterval(timer)
    }
  }, [hiddenIds])

  const hideTerminal = async (item: TrackedWorkItem, bucket: HideBucket): Promise<void> => {
    setHiddenIds((previous) => new Set([...previous, item.id]))
    setBoard((previous) => withoutItem(previous, bucket, item.id))
    try {
      await hideTrackedWorkItem({ id: item.id, status: item.status })
    } catch (error) {
      setHiddenIds((previous) => {
        const next = new Set(previous)
        next.delete(item.id)
        return next
      })
      setBoard((previous) => withItemRestored(previous, bucket, item))
      throw error
    }
  }

  const hideDone = (item: TrackedWorkItem): Promise<void> => hideTerminal(item, 'done')

  const dismissFailed = async (): Promise<void> => {
    const items = [...board.failed]
    if (items.length === 0) {
      return
    }
    // Optimistically clear the whole failed column, then hide each item.
    setHiddenIds((previous) => new Set([...previous, ...items.map((item) => item.id)]))
    setBoard((previous) => ({ ...previous, failed: [] }))
    const results = await Promise.allSettled(
      items.map((item) => hideTerminal(item, 'failed')),
    )
    const rejected = results.find(
      (result): result is PromiseRejectedResult => result.status === 'rejected',
    )
    if (rejected !== undefined) {
      throw rejected.reason
    }
  }

  return { ...board, hideDone, dismissFailed }
}
