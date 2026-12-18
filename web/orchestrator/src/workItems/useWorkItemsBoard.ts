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

export type WorkItemsBoardState = WorkItemsBoardColumns & {
  readonly hideDone: (item: TrackedWorkItem) => Promise<void>
  readonly hideAllDone: () => Promise<void>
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
  failed: terminal.filter((item) => item.status === 'failed'),
  canceled: terminal.filter((item) => item.status === 'canceled'),
})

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

  const hideDone = async (item: TrackedWorkItem): Promise<void> => {
    setHiddenIds((previous) => new Set([...previous, item.id]))
    setBoard((previous) => ({
      ...previous,
      done: previous.done.filter((entry) => entry.id !== item.id),
    }))
    try {
      await hideTrackedWorkItem({ id: item.id, status: item.status })
    } catch (error) {
      setHiddenIds((previous) => {
        const next = new Set(previous)
        next.delete(item.id)
        return next
      })
      setBoard((previous) => ({
        ...previous,
        done: [...previous.done, item],
      }))
      throw error
    }
  }

  const hideAllDone = async (): Promise<void> => {
    const items = board.done
    if (items.length === 0) {
      return
    }
    setHiddenIds((previous) => new Set([...previous, ...items.map((item) => item.id)]))
    setBoard((previous) => ({ ...previous, done: [] }))
    const results = await Promise.allSettled(
      items.map((item) => hideTrackedWorkItem({ id: item.id, status: item.status })),
    )
    const failedItems = items.filter((_, index) => results[index]?.status === 'rejected')
    if (failedItems.length === 0) {
      return
    }
    setHiddenIds((previous) => {
      const next = new Set(previous)
      for (const item of failedItems) {
        next.delete(item.id)
      }
      return next
    })
    setBoard((previous) => ({
      ...previous,
      done: [...previous.done, ...failedItems],
    }))
    throw new Error(`Hide failed for ${failedItems.length} item(s)`)
  }

  return { ...board, hideDone, hideAllDone }
}
