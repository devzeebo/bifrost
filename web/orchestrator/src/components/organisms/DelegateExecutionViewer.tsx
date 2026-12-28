import { useMemo, useState, type ReactNode } from 'react'
import type { DelegateExecutionState } from '../../delegateWorkflows/execution'
import { snapshotToDrawing, type WorkflowSnapshotGraph } from '../../workItems/nodeExecutions'
import { isActiveStatus, type TrackedWorkItemStatus } from '../../workItems/types'
import { isWorkItemInputNode, WORK_ITEM_INPUT_STYLE } from '../../workflows/drawing'
import { buildStepViews, DelegateLogStream, type StepView } from './DelegateLogStream'
import type { RootWorkItem } from './ExecutionLogStream'
import { WorkflowCanvas, type WorkflowCanvasNodeFace } from './WorkflowCanvas'

type DelegateExecutionViewerProps = {
  readonly rootWorkItemId: string
  readonly rootWorkItemData?: unknown
  readonly status: TrackedWorkItemStatus
  readonly snapshot: WorkflowSnapshotGraph | null
  readonly state: DelegateExecutionState | null
  readonly output: unknown
  readonly leading?: ReactNode
}

const noopMove = (_nodeId: string, _x: number, _y: number): void => {}
const noopConnect = (_outputPortId: string, _inputPortId: string): void => {}
const noopRemove = (_connectionId: string): void => {}

export const DelegateExecutionViewer = ({
  rootWorkItemId,
  rootWorkItemData = null,
  status,
  snapshot,
  state,
  output,
  leading = null,
}: DelegateExecutionViewerProps) => {
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null)
  const [focusRequest, setFocusRequest] = useState(0)
  const drawing = useMemo(() => (snapshot === null ? null : snapshotToDrawing(snapshot)), [snapshot])
  const nodeNames = useMemo(
    () => new Map((snapshot?.nodes ?? []).map((node) => [node.id, node.name])),
    [snapshot],
  )
  const steps = useMemo(() => buildStepViews(state, nodeNames), [state, nodeNames])
  const nodeFaces = useMemo(
    () => buildNodeFaces(snapshot, steps, state, status),
    [snapshot, steps, state, status],
  )
  const root = useMemo((): RootWorkItem | null => {
    const inputNode = drawing?.nodes.find(isWorkItemInputNode)
    if (!inputNode) {
      return null
    }
    return {
      nodeId: inputNode.id,
      nodeName: inputNode.name,
      workItemId: rootWorkItemId,
      data: rootWorkItemData,
    }
  }, [drawing, rootWorkItemId, rootWorkItemData])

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
        <h2 className="text-xs tracking-[0.16em] text-muted uppercase">Delegate workflow execution</h2>
        {drawing !== null ? (
          <div className="relative h-[70vh] min-h-[28rem] split:h-auto split:min-h-0 split:flex-1">
            <WorkflowCanvas
              drawing={drawing}
              selectedNodeId={selectedNodeId}
              highlight={null}
              nodeFaces={nodeFaces}
              interactionMode="view"
              onSelectNode={onSelectNode}
              onMoveNode={noopMove}
              onConnect={noopConnect}
              onRemoveConnection={noopRemove}
            />
          </div>
        ) : (
          <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">
            The delegate workflow has not started yet.
          </p>
        )}
      </div>
      <div className="flex max-h-[80vh] min-h-0 min-w-0 flex-col border border-line bg-surface split:max-h-none">
        <DelegateLogStream
          steps={steps}
          root={root}
          output={output}
          itemStatus={status}
          focusedNodeId={selectedNodeId}
          focusRequest={focusRequest}
        />
      </div>
    </section>
  )
}

const buildNodeFaces = (
  snapshot: WorkflowSnapshotGraph | null,
  steps: readonly StepView[],
  state: DelegateExecutionState | null,
  status: TrackedWorkItemStatus,
): ReadonlyMap<string, WorkflowCanvasNodeFace> => {
  const faces = new Map<string, WorkflowCanvasNodeFace>()
  if (state === null) {
    return faces
  }
  for (const node of snapshot?.nodes ?? []) {
    if (node.style === WORK_ITEM_INPUT_STYLE) {
      faces.set(node.id, 'succeeded')
    }
  }
  for (const step of steps) {
    if (!step.active) {
      faces.set(step.nodeId, 'succeeded')
    }
  }
  if (state.active !== null) {
    const live = state.active.kind === 'gate' ? 'waiting' : 'running'
    faces.set(state.active.nodeId, isActiveStatus(status) ? live : 'failed')
  }
  return faces
}
