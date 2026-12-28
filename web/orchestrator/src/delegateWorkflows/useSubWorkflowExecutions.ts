import { useEffect, useState } from 'react'
import { fetchLedgerWorkItem } from '../workItems/ledgerWorkItem'
import {
  fetchNodeExecutionsForRoot,
  readWorkflowSnapshotGraph,
  snapshotToDrawing,
  type NodeExecutionRow,
} from '../workItems/nodeExecutions'
import { isActiveStatus } from '../workItems/types'
import type { WorkflowNode } from '../workflows/types'

export type SubWorkflowExecutions =
  | { readonly kind: 'not-started' }
  | { readonly kind: 'loading' }
  | { readonly kind: 'error'; readonly message: string }
  | {
      readonly kind: 'ready'
      readonly nodes: readonly WorkflowNode[]
      readonly nodeExecutions: readonly NodeExecutionRow[]
    }

const POLL_MS = 2_000

export const useSubWorkflowExecutions = (
  subWorkItemId: string | null,
  active: boolean,
): SubWorkflowExecutions => {
  const [state, setState] = useState<SubWorkflowExecutions>(
    subWorkItemId === null ? { kind: 'not-started' } : { kind: 'loading' },
  )

  useEffect(() => {
    if (subWorkItemId === null) {
      setState({ kind: 'not-started' })
      return
    }
    let cancelled = false
    let timer: ReturnType<typeof setTimeout> | undefined

    const load = async () => {
      try {
        const ledger = await fetchLedgerWorkItem(subWorkItemId)
        const graph = readWorkflowSnapshotGraph(ledger.metadata)
        const nodes = graph === null ? [] : snapshotToDrawing(graph).nodes
        const nodeExecutions = await fetchNodeExecutionsForRoot(subWorkItemId, ledger.metadata)
        if (cancelled) {
          return
        }
        setState({ kind: 'ready', nodes, nodeExecutions })
        if (active || nodeExecutions.some(isActiveRow)) {
          timer = setTimeout(() => {
            void load()
          }, POLL_MS)
        }
      } catch (error) {
        if (cancelled) {
          return
        }
        setState({
          kind: 'error',
          message: error instanceof Error ? error.message : 'Failed to load sub-workflow',
        })
        if (active) {
          timer = setTimeout(() => {
            void load()
          }, POLL_MS)
        }
      }
    }

    void load()
    return () => {
      cancelled = true
      if (timer !== undefined) {
        clearTimeout(timer)
      }
    }
  }, [subWorkItemId, active])

  return state
}

const isActiveRow = (row: NodeExecutionRow): boolean =>
  row.status !== 'waiting' && isActiveStatus(row.status)
