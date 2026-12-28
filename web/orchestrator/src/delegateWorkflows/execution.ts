import { parseSnapshotGraph, type WorkflowSnapshotGraph } from '../workItems/nodeExecutions'

export const WORK_ITEM_METADATA_DELEGATE_WORKFLOW_ID_KEY = 'delegateWorkflowId'
export const WORK_ITEM_METADATA_DELEGATE_WORKFLOW_SNAPSHOT_KEY = 'delegateWorkflowSnapshot'
export const WORK_ITEM_METADATA_DELEGATE_EXECUTION_STATE_KEY = 'delegateExecutionState'
export const WORK_ITEM_METADATA_WORKFLOW_OUTPUT_KEY = 'workflowOutput'

export type DelegateDecision = {
  readonly workflow: string
  readonly reasoning: string
  /** True when a gate chose the target instead of the router. */
  readonly forced: boolean
}

/** `workflow` runs a sub-workflow, `gate` waits on a script; null for the output step. */
export type DelegateStepKind = 'workflow' | 'gate'

export type DelegateStep = {
  readonly index: number
  readonly nodeId: string
  readonly nodeName: string | null
  readonly kind: DelegateStepKind | null
  readonly workflowId: string | null
  readonly subWorkItemId: string | null
  readonly input: unknown
  readonly output: unknown
  readonly decision: DelegateDecision | null
}

export type DelegateActiveStep = {
  readonly nodeId: string
  readonly kind: DelegateStepKind | null
  readonly subWorkItemId: string | null
  readonly input: unknown
  readonly workItem: unknown
  readonly decision: DelegateDecision | null
}

export type DelegateExecutionState = {
  readonly currentNodeId: string | null
  readonly active: DelegateActiveStep | null
  readonly steps: readonly DelegateStep[]
}

export type DelegateExecution = {
  readonly delegateWorkflowId: string
  readonly snapshot: WorkflowSnapshotGraph | null
  readonly state: DelegateExecutionState | null
  readonly output: unknown
}

export const readDelegateExecution = (
  metadata: Readonly<Record<string, unknown>>,
): DelegateExecution | null => {
  const id = metadata[WORK_ITEM_METADATA_DELEGATE_WORKFLOW_ID_KEY]
  if (typeof id !== 'string') {
    return null
  }
  return {
    delegateWorkflowId: id,
    snapshot: parseSnapshotGraph(metadata[WORK_ITEM_METADATA_DELEGATE_WORKFLOW_SNAPSHOT_KEY]),
    state: parseDelegateExecutionState(metadata[WORK_ITEM_METADATA_DELEGATE_EXECUTION_STATE_KEY]),
    output: metadata[WORK_ITEM_METADATA_WORKFLOW_OUTPUT_KEY] ?? null,
  }
}

export const parseDelegateExecutionState = (raw: unknown): DelegateExecutionState | null => {
  if (!isRecord(raw)) {
    return null
  }
  const activeNodeId = stringOrNull(raw.activeNodeId)
  return {
    currentNodeId: stringOrNull(raw.currentNodeId),
    active:
      activeNodeId === null
        ? null
        : {
            nodeId: activeNodeId,
            kind: parseKind(raw.activeKind),
            subWorkItemId: stringOrNull(raw.activeSubWorkItemId),
            input: raw.activeInput ?? null,
            workItem: raw.activeWorkItem ?? null,
            decision: parseDecision(raw.activeDecision),
          },
    steps: Array.isArray(raw.steps) ? raw.steps.flatMap(parseStep) : [],
  }
}

const parseStep = (raw: unknown): DelegateStep[] => {
  if (!isRecord(raw) || typeof raw.index !== 'number' || typeof raw.nodeId !== 'string') {
    return []
  }
  return [
    {
      index: raw.index,
      nodeId: raw.nodeId,
      nodeName: stringOrNull(raw.nodeName),
      kind: parseKind(raw.kind),
      workflowId: stringOrNull(raw.workflowId),
      subWorkItemId: stringOrNull(raw.subWorkItemId),
      input: raw.input ?? null,
      output: raw.output ?? null,
      decision: parseDecision(raw.decision),
    },
  ]
}

const parseDecision = (raw: unknown): DelegateDecision | null =>
  isRecord(raw) && typeof raw.workflow === 'string' && typeof raw.reasoning === 'string'
    ? { workflow: raw.workflow, reasoning: raw.reasoning, forced: raw.forced === true }
    : null

const parseKind = (raw: unknown): DelegateStepKind | null =>
  raw === 'workflow' || raw === 'gate' ? raw : null

const stringOrNull = (value: unknown): string | null => (typeof value === 'string' ? value : null)

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value)
