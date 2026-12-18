import { useMemo, useState } from 'react'
import { Link } from '@tanstack/react-router'
import type {
  DelegateDecision,
  DelegateExecutionState,
  DelegateStep,
} from '../../delegateWorkflows/execution'
import { snapshotToDrawing, type WorkflowSnapshotGraph } from '../../workItems/nodeExecutions'
import { isActiveStatus, type TrackedWorkItemStatus } from '../../workItems/types'
import { WORK_ITEM_INPUT_STYLE } from '../../workflows/drawing'
import { NodeId } from '../atoms/NodeId'
import { StatusMark } from '../atoms/StatusMark'
import { WorkflowCanvas, type WorkflowCanvasNodeFace } from './WorkflowCanvas'

type DelegateExecutionViewerProps = {
  readonly status: TrackedWorkItemStatus
  readonly snapshot: WorkflowSnapshotGraph | null
  readonly state: DelegateExecutionState | null
  readonly output: unknown
}

type StepView = {
  readonly key: string
  readonly nodeId: string
  readonly nodeName: string
  readonly subWorkItemId: string | null
  readonly input: unknown
  readonly output: unknown
  readonly decision: DelegateDecision | null
  readonly active: boolean
}

const noopMove = (_nodeId: string, _x: number, _y: number): void => {}
const noopConnect = (_outputPortId: string, _inputPortId: string): void => {}
const noopRemove = (_connectionId: string): void => {}

export const DelegateExecutionViewer = ({
  status,
  snapshot,
  state,
  output,
}: DelegateExecutionViewerProps) => {
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null)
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
  const visibleSteps =
    selectedNodeId === null ? steps : steps.filter((step) => step.nodeId === selectedNodeId)

  return (
    <section className="flex flex-col gap-4">
      <h2 className="text-xs tracking-[0.16em] text-muted uppercase">Delegate workflow execution</h2>
      {drawing !== null ? (
        <div className="relative h-[28rem] min-h-0">
          <WorkflowCanvas
            drawing={drawing}
            selectedNodeId={selectedNodeId}
            highlight={null}
            nodeFaces={nodeFaces}
            interactionMode="view"
            onSelectNode={setSelectedNodeId}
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
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="text-xs tracking-[0.16em] text-muted uppercase">
          Steps{selectedNodeId !== null ? ` · ${nodeNames.get(selectedNodeId) ?? 'node'}` : ''}
        </h2>
        {selectedNodeId !== null ? (
          <button
            type="button"
            className="text-sm text-muted underline hover:text-fg"
            onClick={() => setSelectedNodeId(null)}
          >
            Show all steps
          </button>
        ) : null}
      </div>
      {visibleSteps.length === 0 ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">
          No steps recorded yet.
        </p>
      ) : (
        <ol className="flex flex-col gap-3">
          {visibleSteps.map((step) => (
            <StepCard key={step.key} step={step} status={status} />
          ))}
        </ol>
      )}
      {output !== null && output !== undefined ? (
        <section className="flex flex-col gap-3">
          <h2 className="text-xs tracking-[0.16em] text-muted uppercase">Workflow output</h2>
          <JsonBlock value={output} />
        </section>
      ) : null}
    </section>
  )
}

const StepCard = ({ step, status }: { readonly step: StepView; readonly status: TrackedWorkItemStatus }) => (
  <li
    data-delegate-step={step.key}
    className="flex flex-col gap-3 border border-line bg-surface px-5 py-4"
  >
    <div className="flex flex-wrap items-center justify-between gap-3">
      <span className="text-sm text-fg">{step.nodeName}</span>
      <div className="flex flex-wrap items-center gap-4">
        {step.subWorkItemId !== null ? (
          <Link
            to="/work-items/$workItemId"
            params={{ workItemId: step.subWorkItemId }}
            className="text-sm text-muted hover:text-fg"
          >
            sub work item <NodeId id={step.subWorkItemId} />
          </Link>
        ) : null}
        <StatusMark {...stepMark(step, status)} />
      </div>
    </div>
    {step.decision !== null ? (
      <div className="flex flex-col gap-1">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Routing decision</span>
        <p className="text-sm text-fg">{step.decision.reasoning}</p>
      </div>
    ) : null}
    <details>
      <summary className="cursor-pointer text-sm text-muted">Input</summary>
      <JsonBlock value={step.input} />
    </details>
    {step.active ? null : (
      <details>
        <summary className="cursor-pointer text-sm text-muted">Output</summary>
        <JsonBlock value={step.output} />
      </details>
    )}
  </li>
)

const JsonBlock = ({ value }: { readonly value: unknown }) => (
  <pre className="mt-2 overflow-x-auto whitespace-pre-wrap border border-line px-4 py-3 text-xs text-fg">
    {value === null || value === undefined ? 'null' : JSON.stringify(value, null, 2)}
  </pre>
)

const stepMark = (step: StepView, status: TrackedWorkItemStatus) => {
  if (!step.active) {
    return { tone: 'live' as const, label: 'completed' }
  }
  if (isActiveStatus(status)) {
    return { tone: 'live' as const, label: 'running' }
  }
  return { tone: 'quiet' as const, label: status }
}

const buildStepViews = (
  state: DelegateExecutionState | null,
  nodeNames: ReadonlyMap<string, string>,
): readonly StepView[] => {
  if (state === null) {
    return []
  }
  const completed = state.steps.map(
    (step: DelegateStep): StepView => ({
      key: `step-${step.index}`,
      nodeId: step.nodeId,
      nodeName: step.nodeName ?? nodeNames.get(step.nodeId) ?? 'node',
      subWorkItemId: step.subWorkItemId,
      input: step.input,
      output: step.output,
      decision: step.decision,
      active: false,
    }),
  )
  if (state.active === null) {
    return completed
  }
  return [
    ...completed,
    {
      key: 'active',
      nodeId: state.active.nodeId,
      nodeName: nodeNames.get(state.active.nodeId) ?? 'node',
      subWorkItemId: state.active.subWorkItemId,
      input: state.active.workItem ?? state.active.input,
      output: null,
      decision: state.active.decision,
      active: true,
    },
  ]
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
    faces.set(state.active.nodeId, isActiveStatus(status) ? 'running' : 'failed')
  }
  return faces
}
