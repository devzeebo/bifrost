import { describe, expect } from 'vitest'
import test from 'vitest-gwt'
import { readDelegateExecution, type DelegateExecution } from './execution'

describe('delegate execution metadata', () => {
  test('returns null for work items that are not delegate roots', {
    given: {
      metadata_without_a_delegate_workflow_id,
    },
    when: {
      reading_the_delegate_execution,
    },
    then: {
      execution_is_null,
    },
  })

  test('reads steps, decisions (forced or routed), and the active sub-workflow run', {
    given: {
      metadata_for_a_running_delegate_root,
    },
    when: {
      reading_the_delegate_execution,
    },
    then: {
      completed_steps_are_read,
      active_step_is_read,
    },
  })

  test('skips malformed steps', {
    given: {
      metadata_with_malformed_steps,
    },
    when: {
      reading_the_delegate_execution,
    },
    then: {
      only_valid_steps_remain,
    },
  })

  test('a delegate root that has not started has no snapshot or state', {
    given: {
      metadata_with_only_a_delegate_workflow_id,
    },
    when: {
      reading_the_delegate_execution,
    },
    then: {
      execution_has_no_snapshot_or_state,
    },
  })
})

type Context = {
  metadata: Record<string, unknown>
  execution: DelegateExecution | null
}

function metadata_without_a_delegate_workflow_id(this: Context) {
  this.metadata = { workflowId: 'wf-1' }
}

function metadata_with_only_a_delegate_workflow_id(this: Context) {
  this.metadata = { delegateWorkflowId: 'dw-1' }
}

function metadata_for_a_running_delegate_root(this: Context) {
  this.metadata = {
    delegateWorkflowId: 'dw-1',
    delegateExecutionState: {
      currentNodeId: 'review',
      activeNodeId: 'fix',
      activeKind: 'workflow',
      activeSubWorkItemId: 'sub-2',
      activeInput: { data: { approved: false } },
      activeWorkItem: { data: { notes: 'fix it' }, workspace: 'ws' },
      activeDecision: {
        workflow: 'wf-fix',
        reasoning: "Gate 'Review' navigated to 'fix'.",
        forced: true,
      },
      steps: [
        {
          index: 0,
          nodeId: 'review',
          nodeName: 'Review',
          kind: 'gate',
          workflowId: 'wf-review',
          subWorkItemId: 'sub-1',
          input: { data: { pr: 1 } },
          output: { data: { approved: false } },
          decision: { workflow: 'wf-review', reasoning: 'Start with a review.' },
        },
      ],
    },
  }
}

function metadata_with_malformed_steps(this: Context) {
  this.metadata = {
    delegateWorkflowId: 'dw-1',
    delegateExecutionState: {
      currentNodeId: 'a',
      steps: [{ index: 0, nodeId: 'a' }, { nodeId: 'b' }, 'nope', { index: 2 }],
    },
  }
}

function reading_the_delegate_execution(this: Context) {
  this.execution = readDelegateExecution(this.metadata)
}

function execution_is_null(this: Context) {
  expect(this.execution).toBeNull()
}

function completed_steps_are_read(this: Context) {
  expect(this.execution?.state?.steps).toEqual([
    {
      index: 0,
      nodeId: 'review',
      nodeName: 'Review',
      kind: 'gate',
      workflowId: 'wf-review',
      subWorkItemId: 'sub-1',
      input: { data: { pr: 1 } },
      output: { data: { approved: false } },
      decision: { workflow: 'wf-review', reasoning: 'Start with a review.', forced: false },
    },
  ])
}

function active_step_is_read(this: Context) {
  expect(this.execution?.state?.active).toEqual({
    nodeId: 'fix',
    kind: 'workflow',
    subWorkItemId: 'sub-2',
    input: { data: { approved: false } },
    workItem: { data: { notes: 'fix it' }, workspace: 'ws' },
    decision: { workflow: 'wf-fix', reasoning: "Gate 'Review' navigated to 'fix'.", forced: true },
  })
}

function only_valid_steps_remain(this: Context) {
  expect(this.execution?.state?.steps.map((step) => step.nodeId)).toEqual(['a'])
  expect(this.execution?.state?.active).toBeNull()
}

function execution_has_no_snapshot_or_state(this: Context) {
  expect(this.execution).toEqual({
    delegateWorkflowId: 'dw-1',
    snapshot: null,
    state: null,
    output: null,
  })
}
