import { Link } from '@tanstack/react-router'
import type {
  DelegateDecision,
  DelegateExecutionState,
  DelegateStep,
} from '../../delegateWorkflows/execution'
import { useSubWorkflowExecutions } from '../../delegateWorkflows/useSubWorkflowExecutions'
import { isActiveStatus, type TrackedWorkItemStatus } from '../../workItems/types'
import { NodeId } from '../atoms/NodeId'
import { StatusMark } from '../atoms/StatusMark'
import {
  GroupShell,
  JsonSection,
  LogStreamPanel,
  NodeLogGroups,
  RootGroup,
  type RootWorkItem,
} from './ExecutionLogStream'

export type StepView = {
  readonly key: string
  readonly nodeId: string
  readonly nodeName: string
  readonly kind: 'workflow' | 'gate'
  readonly subWorkItemId: string | null
  readonly input: unknown
  readonly output: unknown
  readonly decision: DelegateDecision | null
  readonly active: boolean
}

type DelegateLogStreamProps = {
  readonly steps: readonly StepView[]
  readonly root: RootWorkItem | null
  readonly output: unknown
  readonly itemStatus: TrackedWorkItemStatus
  readonly focusedNodeId: string | null
  readonly focusRequest: number
}

const WORKFLOW_OUTPUT_GROUP = 'workflow-output'

export const DelegateLogStream = ({
  steps,
  root,
  output,
  itemStatus,
  focusedNodeId,
  focusRequest,
}: DelegateLogStreamProps) => (
  <LogStreamPanel focusedId={focusedNodeId} focusRequest={focusRequest}>
    {root !== null ? <RootGroup root={root} /> : null}
    {steps.length === 0 ? (
      <p className="px-2 py-3 text-sm text-muted">No steps recorded yet.</p>
    ) : null}
    {steps.map((step) => (
      <StepGroup key={step.key} step={step} itemStatus={itemStatus} />
    ))}
    {output !== null && output !== undefined ? (
      <GroupShell
        groupId={WORKFLOW_OUTPUT_GROUP}
        focusId={WORKFLOW_OUTPUT_GROUP}
        title="Workflow output"
        subtitle="delegate"
        status={<StatusMark tone="live" label="completed" />}
      >
        <JsonSection label="Output" value={output} empty="No output recorded." />
      </GroupShell>
    ) : null}
  </LogStreamPanel>
)

const StepGroup = ({
  step,
  itemStatus,
}: {
  readonly step: StepView
  readonly itemStatus: TrackedWorkItemStatus
}) => {
  const running = step.active && isActiveStatus(itemStatus)
  const gate = step.kind === 'gate'
  const sub = useSubWorkflowExecutions(gate ? null : step.subWorkItemId, running && !gate)

  return (
    <>
      <GroupShell
        groupId={step.key}
        focusId={step.nodeId}
        title={step.nodeName}
        subtitle={gate ? 'gate' : 'execute workflow'}
        status={<StatusMark {...stepMark(step, itemStatus)} />}
        extraAttributes={{ 'data-delegate-step': step.key, 'data-step-kind': step.kind }}
      >
        {step.subWorkItemId !== null ? (
          <Link
            to="/work-items/$workItemId"
            params={{ workItemId: step.subWorkItemId }}
            className="text-xs text-muted hover:text-fg"
          >
            sub work item <NodeId id={step.subWorkItemId} />
          </Link>
        ) : null}
        <JsonSection label="Input" value={step.input} empty="No input recorded." />
        {step.decision !== null ? (
          <div className="flex flex-col gap-1" data-log-section="decision">
            <span className="text-[10px] tracking-[0.14em] text-muted uppercase">
              {step.decision.forced ? 'Routing decision (gate)' : 'Routing decision'}
            </span>
            <p className="text-xs text-fg">{step.decision.reasoning}</p>
          </div>
        ) : null}
        {gate && running ? (
          <p className="text-xs text-muted" data-log-section="gate-waiting">
            Waiting for gate…
          </p>
        ) : null}
        {!gate && sub.kind === 'not-started' ? (
          <p className="text-xs text-muted">Sub-workflow not started yet.</p>
        ) : null}
        {sub.kind === 'loading' ? <p className="text-xs text-muted">Loading sub-workflow…</p> : null}
        {sub.kind === 'error' ? <p className="text-xs text-signal">{sub.message}</p> : null}
        <JsonSection
          label="Output"
          value={step.active ? null : step.output}
          empty={running ? 'Outputs pending…' : 'No output recorded.'}
        />
      </GroupShell>
      {sub.kind === 'ready' ? (
        <NodeLogGroups
          nodeExecutions={sub.nodeExecutions}
          nodes={sub.nodes}
          idPrefix={`${step.key}:`}
          titlePrefix={step.nodeName}
        />
      ) : null}
    </>
  )
}

export const stepMark = (step: StepView, status: TrackedWorkItemStatus) => {
  if (!step.active) {
    return { tone: 'live' as const, label: 'completed' }
  }
  if (isActiveStatus(status)) {
    return { tone: 'live' as const, label: step.kind === 'gate' ? 'waiting' : 'running' }
  }
  return { tone: 'quiet' as const, label: status }
}

export const buildStepViews = (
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
      kind: step.kind === 'gate' ? 'gate' : 'workflow',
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
      kind: state.active.kind === 'gate' ? 'gate' : 'workflow',
      subWorkItemId: state.active.subWorkItemId,
      input: state.active.workItem ?? state.active.input,
      output: null,
      decision: state.active.decision,
      active: true,
    },
  ]
}
