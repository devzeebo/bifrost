import {
  useEffect,
  useMemo,
  useRef,
  useState,
  type Dispatch,
  type SetStateAction,
} from 'react'
import {
  executionInputsFromIssued,
  executionOutputsFromProduced,
  snapshotToDrawing,
  type NodeExecutionFace,
  type NodeExecutionRow,
  type WorkflowSnapshotGraph,
} from '../../workItems/nodeExecutions'
import { fetchRunsForWorkItem } from '../../workItems/runs'
import type { WorkItemRun } from '../../workItems/types'
import { isWorkItemInputNode } from '../../workflows/drawing'
import type { SaveRefusalHighlight, WorkflowNode } from '../../workflows/types'
import { StatusMark } from '../atoms/StatusMark'
import { NodeId } from '../atoms/NodeId'
import {
  ExecutionLogPopout,
  type ExecutionLogPopoutModel,
} from './ExecutionLogPopout'
import { RunList } from './RunList'
import { WorkflowCanvas, type WorkflowCanvasNodeFace } from './WorkflowCanvas'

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
  const [popouts, setPopouts] = useState<readonly ExecutionLogPopoutModel[]>([])
  const autoOpenedRef = useRef(new Set<string>())
  const stageRef = useRef<HTMLDivElement>(null)

  const executionsByNodeId = useMemo(() => {
    const map = new Map<string, NodeExecutionRow>()
    for (const row of nodeExecutions) {
      if (row.nodeId !== null) {
        map.set(row.nodeId, row)
      }
    }
    return map
  }, [nodeExecutions])

  const nodeFaces = useMemo(() => {
    const map = new Map<string, WorkflowCanvasNodeFace>()
    for (const row of nodeExecutions) {
      if (row.nodeId === null) {
        continue
      }
      map.set(row.nodeId, canvasFaceFor(row.face))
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

  const selectedIssuedWorkItemId = selection.kind === 'issued' ? selection.workItemId : null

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

  // Auto-open live log popouts for running harness/script nodes.
  useEffect(() => {
    const running = nodeExecutions.filter(
      (row) =>
        row.nodeId !== null &&
        row.workItemId !== null &&
        (row.face === 'running' || row.face === 'claimed' || row.face === 'executing'),
    )
    for (const row of running) {
      const key = row.workItemId!
      if (autoOpenedRef.current.has(key)) {
        continue
      }
      autoOpenedRef.current.add(key)
      void openPopoutForRow(row, drawing.nodes, setPopouts, stageRef.current)
    }

    setPopouts((current) =>
      current.map((popout) => {
        const row = nodeExecutions.find((candidate) => candidate.workItemId === popout.workItemId)
        if (!row) {
          return popout
        }
        const active =
          row.face === 'running' || row.face === 'claimed' || row.face === 'executing'
        return active === popout.active ? popout : { ...popout, active }
      }),
    )
  }, [nodeExecutions, drawing.nodes])

  const onSelectNode = (nodeId: string | null) => {
    setSelectedNodeId(nodeId)
    if (nodeId === null) {
      return
    }
    const row = executionsByNodeId.get(nodeId)
    if (!row?.workItemId) {
      return
    }
    const existing = popouts.find((popout) => popout.workItemId === row.workItemId)
    if (existing) {
      return
    }
    if (
      row.face === 'running' ||
      row.face === 'claimed' ||
      row.face === 'executing' ||
      row.face === 'succeeded' ||
      row.face === 'failed'
    ) {
      autoOpenedRef.current.add(row.workItemId)
      void openPopoutForRow(row, drawing.nodes, setPopouts, stageRef.current)
    }
  }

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
      <div ref={stageRef} className="relative h-[28rem] min-h-0">
        <WorkflowCanvas
          drawing={drawing}
          selectedNodeId={selectedNodeId}
          highlight={highlight}
          nodeFaces={nodeFaces}
          interactionMode="view"
          onSelectNode={onSelectNode}
          onMoveNode={noopMove}
          onConnect={noopConnect}
          onRemoveConnection={noopRemove}
        />
        {popouts.map((popout) => (
          <ExecutionLogPopout
            key={popout.key}
            model={popout}
            onClose={(key) => {
              setPopouts((current) => current.filter((entry) => entry.key !== key))
            }}
            onMove={(key, x, y) => {
              setPopouts((current) =>
                current.map((entry) => (entry.key === key ? { ...entry, x, y } : entry)),
              )
            }}
          />
        ))}
      </div>
      <SelectedNodePanel
        selection={selection}
        runsState={runsState}
        rootWorkItemData={rootWorkItemData}
      />
    </section>
  )
}

const openPopoutForRow = async (
  row: NodeExecutionRow,
  nodes: readonly WorkflowNode[],
  setPopouts: Dispatch<SetStateAction<readonly ExecutionLogPopoutModel[]>>,
  stage: HTMLDivElement | null,
): Promise<void> => {
  if (row.workItemId === null || row.nodeId === null) {
    return
  }
  let runs: readonly WorkItemRun[] = []
  try {
    runs = await fetchRunsForWorkItem(row.workItemId)
  } catch {
    return
  }
  const openRun =
    runs.find((run) => run.outcome === null) ??
    runs.reduce<WorkItemRun | null>(
      (best, candidate) =>
        best === null || candidate.position > best.position ? candidate : best,
      null,
    )
  if (openRun === null) {
    return
  }

  const node = nodes.find((candidate) => candidate.id === row.nodeId)
  const style = styleFromNode(node)
  const active = row.face === 'running' || row.face === 'claimed' || row.face === 'executing'
  const offset = Math.floor(Math.random() * 40)
  const origin = stage?.getBoundingClientRect()
  const x = 24 + offset
  const y = 24 + offset

  setPopouts((current) => {
    if (current.some((entry) => entry.workItemId === row.workItemId)) {
      return current
    }
    return [
      ...current,
      {
        key: row.workItemId!,
        runId: openRun.id,
        workItemId: row.workItemId!,
        nodeName: row.nodeName ?? node?.name ?? 'node',
        style,
        active,
        x: origin ? x : 24,
        y: origin ? y : 24,
      },
    ]
  })
}

const styleFromNode = (
  node: WorkflowNode | undefined,
): ExecutionLogPopoutModel['style'] => {
  const style = node?.definition?.style
  if (style === 'harness' || style === 'script') {
    return style
  }
  return 'unknown'
}

const canvasFaceFor = (face: NodeExecutionFace): WorkflowCanvasNodeFace => {
  switch (face) {
    case 'claimed':
    case 'running':
    case 'executing':
      return 'running'
    case 'succeeded':
      return 'succeeded'
    case 'failed':
    case 'canceled':
      return 'failed'
    case 'pending':
    case 'waiting':
    case 'needs-attention':
      return 'waiting'
  }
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
