import { useMemo, useState, type ReactNode } from 'react'
import {
  snapshotToDrawing,
  type NodeExecutionFace,
  type NodeExecutionRow,
  type WorkflowSnapshotGraph,
} from '../../workItems/nodeExecutions'
import { isWorkItemInputNode } from '../../workflows/drawing'
import type { SaveRefusalHighlight } from '../../workflows/types'
import { ExecutionLogStream, type RootWorkItem } from './ExecutionLogStream'
import { WorkflowCanvas, type WorkflowCanvasNodeFace } from './WorkflowCanvas'

type WorkflowExecutionViewerProps = {
  readonly rootWorkItemId: string
  readonly rootWorkItemData?: unknown
  readonly snapshot: WorkflowSnapshotGraph
  readonly nodeExecutions: readonly NodeExecutionRow[]
  readonly error?: string | null
  readonly onRetry?: () => void
  readonly leading?: ReactNode
}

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
  leading = null,
}: WorkflowExecutionViewerProps) => {
  const drawing = useMemo(() => snapshotToDrawing(snapshot), [snapshot])
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null)
  const [focusRequest, setFocusRequest] = useState(0)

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

  const root = useMemo((): RootWorkItem | null => {
    const inputNode = drawing.nodes.find(isWorkItemInputNode)
    if (!inputNode) {
      return null
    }
    return {
      nodeId: inputNode.id,
      nodeName: inputNode.name,
      workItemId: rootWorkItemId,
      data: rootWorkItemData,
    }
  }, [drawing.nodes, rootWorkItemId, rootWorkItemData])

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

  const onSelectNode = (nodeId: string | null) => {
    setSelectedNodeId(nodeId)
    if (nodeId !== null) {
      setFocusRequest((current) => current + 1)
    }
  }

  return (
    <section className="grid grid-cols-1 gap-6 split:min-h-0 split:flex-1 split:grid-cols-2 ultrawide:grid-cols-[2fr_1fr]">
      <div className="flex min-h-0 min-w-0 flex-col gap-4">
        {leading}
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
        <div className="relative h-[70vh] min-h-[28rem] split:h-auto split:min-h-0 split:flex-1">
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
        </div>
      </div>
      <div className="flex max-h-[80vh] min-h-0 min-w-0 flex-col border border-line bg-surface split:max-h-none">
        <ExecutionLogStream
          nodeExecutions={nodeExecutions}
          nodes={drawing.nodes}
          focusedNodeId={selectedNodeId}
          focusRequest={focusRequest}
          root={root}
        />
      </div>
    </section>
  )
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
