import { useEffect, useMemo, useState } from 'react'
import {
  executionInputsFromIssued,
  executionOutputsFromProduced,
  snapshotToDrawing,
  type NodeExecutionRow,
  type WorkflowSnapshotGraph,
} from '../../workItems/nodeExecutions'
import { fetchRunsForWorkItem } from '../../workItems/runs'
import type { WorkItemRun } from '../../workItems/types'
import { isWorkItemInputNode } from '../../workflows/drawing'
import type { SaveRefusalHighlight, WorkflowNode } from '../../workflows/types'
import { StatusMark } from '../atoms/StatusMark'
import { NodeId } from '../atoms/NodeId'
import { WorkflowCanvas } from './WorkflowCanvas'
import { RunList } from './RunList'

type WorkflowExecutionViewerProps = {
  readonly rootWorkItemId: string
  readonly rootWorkItemData?: unknown
  readonly snapshot: WorkflowSnapshotGraph
  readonly nodeExecutions: readonly NodeExecutionRow[]
  readonly error?: string | null
  readonly onRetry?: () => void
}

type RunsState =
  | { readonly kind: 'idle' }
  | { readonly kind: 'loading' }
  | { readonly kind: 'error'; readonly message: string }
  | { readonly kind: 'ready'; readonly runs: readonly WorkItemRun[] }

type SelectionTarget =
  | { readonly kind: 'none' }
  | { readonly kind: 'root'; readonly workItemId: string; readonly nodeName: string }
  | {
      readonly kind: 'issued'
      readonly workItemId: string
      readonly nodeName: string
      readonly row: NodeExecutionRow
      readonly outputPorts: readonly { readonly id: string; readonly name: string }[]
    }
  | { readonly kind: 'waiting'; readonly nodeName: string; readonly row: NodeExecutionRow | null }

const noopMove = (_nodeId: string, _x: number, _y: number): void => {}
const noopConnect = (_outputPortId: string, _inputPortId: string): void => {}
const noopRemove = (_connectionId: string): void => {}

export const WorkflowExecutionViewer = ({
  rootWorkItemId,
  rootWorkItemData = null,
  snapshot,
  nodeExecutions,
  error = null,
  onRetry,
}: WorkflowExecutionViewerProps) => {
  const drawing = useMemo(() => snapshotToDrawing(snapshot), [snapshot])
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null)
  const [runsState, setRunsState] = useState<RunsState>({ kind: 'idle' })

  const executionsByNodeId = useMemo(() => {
    const map = new Map<string, NodeExecutionRow>()
    for (const row of nodeExecutions) {
      if (row.nodeId !== null) {
        map.set(row.nodeId, row)
      }
    }
    return map
  }, [nodeExecutions])

  const selection = useMemo(
    (): SelectionTarget =>
      resolveSelection(selectedNodeId, drawing.nodes, executionsByNodeId, rootWorkItemId),
    [selectedNodeId, drawing.nodes, executionsByNodeId, rootWorkItemId],
  )

  const highlight = useMemo((): SaveRefusalHighlight | null => {
    const failed = nodeExecutions
      .filter((row) => row.face === 'failed' && row.nodeId !== null)
      .map((row) => row.nodeId as string)
    if (failed.length === 0) {
      return null
    }
    return {
      connectionIds: [],
      nodeIds: failed,
      message: 'One or more node executions failed.',
    }
  }, [nodeExecutions])

  const selectedIssuedWorkItemId =
    selection.kind === 'issued' ? selection.workItemId : null

  useEffect(() => {
    if (selectedIssuedWorkItemId === null) {
      setRunsState({ kind: 'idle' })
      return
    }
    let cancelled = false
    setRunsState({ kind: 'loading' })
    void fetchRunsForWorkItem(selectedIssuedWorkItemId)
      .then((runs) => {
        if (!cancelled) {
          setRunsState({ kind: 'ready', runs })
        }
      })
      .catch((err: unknown) => {
        if (!cancelled) {
          setRunsState({
            kind: 'error',
            message: err instanceof Error ? err.message : 'Failed to load runs',
          })
        }
      })
    return () => {
      cancelled = true
    }
  }, [selectedIssuedWorkItemId])

  return (
    <section className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="text-xs tracking-[0.16em] text-muted uppercase">Workflow execution</h2>
        {error !== null ? (
          <p className="text-sm text-muted">
            {error}
            {onRetry ? (
              <>
                {' '}
                <button
                  type="button"
                  className="underline text-fg"
                  onClick={() => {
                    onRetry()
                  }}
                >
                  Retry
                </button>
              </>
            ) : null}
          </p>
        ) : null}
      </div>
      <div className="h-[28rem] min-h-0">
        <WorkflowCanvas
          drawing={drawing}
          selectedNodeId={selectedNodeId}
          highlight={highlight}
          interactionMode="view"
          onSelectNode={setSelectedNodeId}
          onMoveNode={noopMove}
          onConnect={noopConnect}
          onRemoveConnection={noopRemove}
        />
      </div>
      <SelectedNodePanel
        selection={selection}
        runsState={runsState}
        rootWorkItemData={rootWorkItemData}
      />
    </section>
  )
}

const SelectedNodePanel = ({
  selection,
  runsState,
  rootWorkItemData,
}: {
  readonly selection: SelectionTarget
  readonly runsState: RunsState
  readonly rootWorkItemData: unknown
}) => {
  if (selection.kind === 'none') {
    return (
      <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">
        Select a node to inspect its runs.
      </p>
    )
  }

  if (selection.kind === 'waiting') {
    return (
      <div className="border border-line bg-surface px-5 py-5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <span className="text-sm text-fg">{selection.nodeName}</span>
          <StatusMark tone="stale" label="waiting on inputs" />
        </div>
        <p className="mt-3 text-sm text-muted">This node has not been issued as a work item yet.</p>
      </div>
    )
  }

  if (selection.kind === 'root') {
    return (
      <div className="flex flex-col gap-3">
        <div className="flex flex-wrap items-center justify-between gap-3 border border-line bg-surface px-5 py-4">
          <div className="flex flex-col gap-1">
            <span className="text-sm text-fg">{selection.nodeName}</span>
            <NodeId id={selection.workItemId} />
          </div>
          <StatusMark tone="live" label="workflow root" />
        </div>
        <section className="flex flex-col gap-3">
          <h2 className="text-xs tracking-[0.16em] text-muted uppercase">Work item body</h2>
          <div className="border border-line bg-surface px-5 py-4">
            {rootWorkItemData === null || rootWorkItemData === undefined ? (
              <p className="text-sm text-muted">No work item body recorded.</p>
            ) : (
              <pre className="overflow-x-auto whitespace-pre-wrap text-xs text-fg">
                {JSON.stringify(rootWorkItemData, null, 2)}
              </pre>
            )}
          </div>
        </section>
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center justify-between gap-3 border border-line bg-surface px-5 py-4">
        <div className="flex flex-col gap-1">
          <span className="text-sm text-fg">{selection.nodeName}</span>
          <NodeId id={selection.workItemId} />
        </div>
        <StatusMark
          tone={toneForFace(selection.row.face)}
          label={labelForFace(selection.row.face)}
        />
      </div>
      {runsState.kind === 'loading' || runsState.kind === 'idle' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">Loading runs…</p>
      ) : null}
      {runsState.kind === 'error' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">{runsState.message}</p>
      ) : null}
      {runsState.kind === 'ready' ? (
        <RunList
          runs={runsState.runs}
          autoExpandLatest
          inputs={executionInputsFromIssued(selection.row.issuedInputs)}
          outputs={executionOutputsFromProduced(
            selection.row.producedOutputs,
            selection.outputPorts,
          )}
        />
      ) : null}
    </div>
  )
}

const resolveSelection = (
  selectedNodeId: string | null,
  nodes: readonly WorkflowNode[],
  executionsByNodeId: ReadonlyMap<string, NodeExecutionRow>,
  rootWorkItemId: string,
): SelectionTarget => {
  if (selectedNodeId === null) {
    return { kind: 'none' }
  }
  const node = nodes.find((candidate) => candidate.id === selectedNodeId)
  if (!node) {
    return { kind: 'none' }
  }
  if (isWorkItemInputNode(node)) {
    return { kind: 'root', workItemId: rootWorkItemId, nodeName: node.name }
  }
  const row = executionsByNodeId.get(selectedNodeId) ?? null
  if (row?.workItemId) {
    return {
      kind: 'issued',
      workItemId: row.workItemId,
      nodeName: row.nodeName ?? node.name,
      row,
      outputPorts: node.outputs.map((port) => ({ id: port.id, name: port.name })),
    }
  }
  return {
    kind: 'waiting',
    nodeName: row?.nodeName ?? node.name,
    row,
  }
}

const toneForFace = (face: NodeExecutionRow['face']) => {
  switch (face) {
    case 'pending':
    case 'waiting':
      return 'stale' as const
    case 'needs-attention':
      return 'quiet' as const
    case 'claimed':
    case 'running':
    case 'executing':
    case 'succeeded':
      return 'live' as const
    case 'failed':
    case 'canceled':
      return 'quiet' as const
  }
}

const labelForFace = (face: NodeExecutionRow['face']): string => {
  switch (face) {
    case 'pending':
      return 'waiting for a worker'
    case 'claimed':
    case 'running':
    case 'executing':
      return face
    case 'needs-attention':
      return 'answer owed'
    case 'waiting':
      return 'waiting on inputs'
    case 'succeeded':
    case 'failed':
    case 'canceled':
      return face
  }
}
