import { useEffect, useState } from 'react'
import { pollIntervalMs } from '../status/freshness'
import { fetchActiveWorkItems } from './activeWorkItems'
import { bucketCockpit, emptyCockpit, type CockpitSections } from './cockpit'
import { hideTrackedWorkItem } from './hideTrackedWorkItem'
import { fetchPendingWorkItems } from './pendingWorkItems'
import { fetchTerminalWorkItems } from './terminalWorkItems'
import type { WorkItemSummary } from './types'

export type WorkItemsBoardState = CockpitSections & {
  readonly hideFinished: (item: WorkItemSummary) => Promise<void>
}

export const useWorkItemsBoard = (): WorkItemsBoardState => {
  const [board, setBoard] = useState<CockpitSections>(emptyCockpit)
  const [hiddenIds, setHiddenIds] = useState<ReadonlySet<string>>(() => new Set())

  useEffect(() => {
    let cancelled = false

    const poll = async (): Promise<void> => {
      try {
        const [pending, active, terminal] = await Promise.all([
          fetchPendingWorkItems().catch(() => [] as readonly WorkItemSummary[]),
          fetchActiveWorkItems().catch(() => [] as readonly WorkItemSummary[]),
          fetchTerminalWorkItems().catch(() => [] as readonly WorkItemSummary[]),
        ])
        if (cancelled) {
          return
        }
        setBoard(bucketCockpit(pending, active, terminal, hiddenIds))
      } catch {
        if (cancelled) {
          return
        }
        setBoard(emptyCockpit)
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

  const hideFinished = async (item: WorkItemSummary): Promise<void> => {
    setHiddenIds((previous) => new Set([...previous, item.id]))
    setBoard((previous) => ({
      ...previous,
      finished: previous.finished.filter((entry) => entry.id !== item.id),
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
        finished: [...previous.finished, item],
      }))
      throw error
    }
  }

  return { ...board, hideFinished }
}
