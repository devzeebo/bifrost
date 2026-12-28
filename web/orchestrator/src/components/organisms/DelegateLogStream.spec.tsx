import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  RouterProvider,
} from '@tanstack/react-router'
import { cleanup, render, waitFor } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { DelegateLogStream, type StepView } from './DelegateLogStream'
import type { RootWorkItem } from './ExecutionLogStream'

const rootWorkItemId = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'
const reviewSubWorkItemId = '77777777-7777-7777-7777-777777777777'
const fixSubWorkItemId = '88888888-8888-8888-8888-888888888888'
const subScriptWorkItemId = '99999999-9999-9999-9999-999999999999'
const subScriptNodeId = '11111111-1111-1111-1111-111111111111'
const subScriptRunId = '22222222-2222-2222-2222-222222222222'

describe('DelegateLogStream', () => {
  withAspect(reset, reset)

  test('step groups show input, decision, and output in order', {
    given: {
      a_completed_review_step,
      a_running_fix_step,
    },
    when: {
      the_stream_renders,
    },
    then: {
      the_step_groups_are_in_order,
      the_review_step_shows_its_input_and_output,
      the_fix_step_shows_its_decision_and_pending_output,
    },
  })

  test('a decision forced by a gate is labeled as the gate’s', {
    given: {
      a_running_fix_step_chosen_by_a_gate,
    },
    when: {
      the_stream_renders,
    },
    then: {
      the_fix_step_labels_the_decision_as_made_by_the_gate,
    },
  })

  test('the running step renders its sub-workflow node logs', {
    given: {
      a_running_fix_step,
      the_fix_sub_workflow_has_a_finished_script_node,
    },
    when: {
      the_stream_renders,
    },
    then: {
      the_fix_step_shows_the_sub_workflow_run_output,
    },
  })

  test('a waiting gate shows its input and a waiting status without a sub-workflow', {
    given: {
      a_waiting_gate_step,
    },
    when: {
      the_stream_renders,
    },
    then: {
      the_gate_step_is_waiting,
    },
  })

  test('a passed gate shows the value it forwarded', {
    given: {
      a_passed_gate_step,
    },
    when: {
      the_stream_renders,
    },
    then: {
      the_gate_step_shows_its_output,
    },
  })

  test('workflow output is the final group', {
    given: {
      a_completed_review_step,
      a_workflow_output,
    },
    when: {
      the_stream_renders,
    },
    then: {
      the_workflow_output_group_is_last,
    },
  })
})

type Context = {
  steps: StepView[]
  output: unknown
  subLedgers: Record<string, unknown>
  subChildren: Record<string, readonly string[]>
  childLedgers: Record<string, unknown>
  fetchMock: ReturnType<typeof vi.fn>
}

function reset(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.steps = []
  this.output = null
  this.subLedgers = {}
  this.subChildren = {}
  this.childLedgers = {}
  this.fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
    const body = JSON.parse(String(init?.body ?? '{}')) as {
      workItemId?: string
      metadata?: { rootWorkItemId?: string }
    }
    const ledgerMatch = /\/get-work-item\/([^/]+)/.exec(url)
    if (ledgerMatch) {
      const id = ledgerMatch[1]!
      const ledger = this.childLedgers[id] ?? this.subLedgers[id]
      if (ledger === undefined) {
        return new Response('{}', { status: 404 })
      }
      return jsonOk(ledger)
    }
    if (url.includes('/list-work-items')) {
      const children = this.subChildren[body.metadata?.rootWorkItemId ?? ''] ?? []
      return jsonOk({ items: children.map((id) => ({ id })) })
    }
    if (url.includes('/get-tracked-work-item/')) {
      return jsonOk({ id: subScriptWorkItemId, status: 'succeeded', holderId: null })
    }
    if (url.includes('/list-runs-for-work-item')) {
      return jsonOk({
        items:
          body.workItemId === subScriptWorkItemId
            ? [
                {
                  id: subScriptRunId,
                  workItemId: subScriptWorkItemId,
                  position: 1,
                  createdAt: '2026-11-09T12:00:00Z',
                  outcome: 'succeeded',
                  outcomeReason: null,
                },
              ]
            : [],
      })
    }
    if (url.includes(`/get-run/${subScriptRunId}`)) {
      return jsonOk({
        id: subScriptRunId,
        workItemId: subScriptWorkItemId,
        position: 1,
        createdAt: '2026-11-09T12:00:00Z',
        outcome: 'succeeded',
        outcomeReason: null,
        data: {
          execution: {
            style: 'script',
            exitCode: 0,
            stdout: 'sub workflow script output',
            stderr: '',
            transcriptTruncated: false,
          },
        },
        metadata: {},
      })
    }
    throw new Error(`unexpected fetch ${url}`)
  })
  vi.stubGlobal('fetch', this.fetchMock)
}

function a_completed_review_step(this: Context) {
  this.steps.push({
    key: 'step-0',
    nodeId: 'review',
    nodeName: 'Review',
    kind: 'workflow',
    subWorkItemId: reviewSubWorkItemId,
    input: { pr: 'review input' },
    output: { approved: 'review output' },
    decision: null,
    active: false,
  })
}

function a_running_fix_step(this: Context) {
  this.steps.push({
    key: 'active',
    nodeId: 'fix',
    nodeName: 'Fix',
    kind: 'workflow',
    subWorkItemId: fixSubWorkItemId,
    input: { notes: 'fix input' },
    output: null,
    decision: { workflow: 'wf-fix', reasoning: 'The reviewer requested changes.', forced: false },
    active: true,
  })
}

function a_running_fix_step_chosen_by_a_gate(this: Context) {
  this.steps.push({
    key: 'active',
    nodeId: 'fix',
    nodeName: 'Fix',
    kind: 'workflow',
    subWorkItemId: fixSubWorkItemId,
    input: { notes: 'fix input' },
    output: null,
    decision: { workflow: 'wf-fix', reasoning: "Gate 'Approval' navigated to 'Fix'.", forced: true },
    active: true,
  })
}

function a_waiting_gate_step(this: Context) {
  this.steps.push({
    key: 'active',
    nodeId: 'approval',
    nodeName: 'Approval',
    kind: 'gate',
    subWorkItemId: null,
    input: { pr: 'gate input' },
    output: null,
    decision: null,
    active: true,
  })
}

function a_passed_gate_step(this: Context) {
  this.steps.push({
    key: 'step-0',
    nodeId: 'approval',
    nodeName: 'Approval',
    kind: 'gate',
    subWorkItemId: null,
    input: { pr: 'gate input' },
    output: { pr: 'gate output' },
    decision: null,
    active: false,
  })
}

function the_fix_sub_workflow_has_a_finished_script_node(this: Context) {
  this.subLedgers[fixSubWorkItemId] = {
    id: fixSubWorkItemId,
    status: 'executing',
    data: {},
    metadata: {
      workflowId: 'wf-fix',
      workflowSnapshot: {
        id: 'wf-fix',
        name: 'fix',
        version: 1,
        nodes: [
          {
            id: subScriptNodeId,
            name: 'sub-script',
            position: { x: 0, y: 0 },
            inputs: [],
            outputs: [],
            definition: { style: 'script', spec: {} },
          },
        ],
        connections: [],
      },
    },
    relationships: [],
    isDeleted: false,
  }
  this.subChildren[fixSubWorkItemId] = [subScriptWorkItemId]
  this.childLedgers[subScriptWorkItemId] = {
    id: subScriptWorkItemId,
    status: 'succeeded',
    data: {},
    metadata: {
      workflowId: 'wf-fix',
      rootWorkItemId: fixSubWorkItemId,
      nodeId: subScriptNodeId,
      nodeName: 'sub-script',
    },
    relationships: [],
    isDeleted: false,
  }
}

function a_workflow_output(this: Context) {
  this.output = { merged: 'final output' }
}

async function the_stream_renders(this: Context) {
  const root: RootWorkItem = {
    nodeId: 'entry',
    nodeName: 'Work item',
    workItemId: rootWorkItemId,
    data: { pr: 1 },
  }
  const stream = () => (
    <DelegateLogStream
      steps={this.steps}
      root={root}
      output={this.output}
      itemStatus="executing"
      focusedNodeId={null}
      focusRequest={0}
    />
  )
  const rootRoute = createRootRoute()
  const indexRoute = createRoute({ getParentRoute: () => rootRoute, path: '/', component: stream })
  const detailRoute = createRoute({
    getParentRoute: () => rootRoute,
    path: '/work-items/$workItemId',
  })
  const router = createRouter({
    routeTree: rootRoute.addChildren([indexRoute, detailRoute]),
    history: createMemoryHistory({ initialEntries: ['/'] }),
  })
  render(<RouterProvider router={router} />)
  await waitFor(() => {
    expect(document.querySelector('[data-execution-log-stream]')).not.toBeNull()
  })
}

function the_step_groups_are_in_order() {
  const groups = [...document.querySelectorAll('[data-execution-log-stream] [data-log-group]')]
    .map((group) => group.getAttribute('data-log-group'))
    .filter((id) => id === 'entry' || id === 'review' || id === 'fix')
  expect(groups).toEqual(['entry', 'review', 'fix'])
}

function the_review_step_shows_its_input_and_output() {
  const review = stepGroup('step-0')
  expect(review?.textContent).toContain('review input')
  expect(review?.textContent).toContain('review output')
}

function the_fix_step_shows_its_decision_and_pending_output() {
  const fix = stepGroup('active')
  expect(fix?.textContent).toContain('fix input')
  expect(fix?.querySelector('[data-log-section="decision"]')?.textContent).toContain(
    'The reviewer requested changes.',
  )
  expect(fix?.textContent).toContain('Outputs pending…')
  expect(fix?.querySelector('[data-log-section="decision"]')?.textContent).not.toContain('(gate)')
}

function the_fix_step_labels_the_decision_as_made_by_the_gate() {
  const decision = stepGroup('active')?.querySelector('[data-log-section="decision"]')
  expect(decision?.textContent).toContain('Routing decision (gate)')
  expect(decision?.textContent).toContain("Gate 'Approval' navigated to 'Fix'.")
}

async function the_fix_step_shows_the_sub_workflow_run_output() {
  await waitFor(() => {
    const nested = document.querySelector(`[data-log-group="active:${subScriptNodeId}"]`)
    expect(nested?.textContent).toContain('sub workflow script output')
    expect(nested?.textContent).toContain('Fix › sub-script')
    expect(stepGroup('active')?.contains(nested!)).toBe(false)
  })
}

function the_gate_step_is_waiting(this: Context) {
  const gate = stepGroup('active')
  expect(gate?.getAttribute('data-step-kind')).toBe('gate')
  expect(gate?.textContent).toContain('gate input')
  expect(gate?.textContent).toContain('waiting')
  expect(gate?.querySelector('[data-log-section="gate-waiting"]')?.textContent).toBe('Waiting for gate…')
  expect(gate?.textContent).not.toContain('Sub-workflow not started yet.')
  expect(gate?.textContent).not.toContain('sub work item')
  expect(this.fetchMock).not.toHaveBeenCalled()
}

function the_gate_step_shows_its_output() {
  const gate = stepGroup('step-0')
  expect(gate?.textContent).toContain('gate output')
  expect(gate?.textContent).toContain('completed')
  expect(gate?.querySelector('[data-log-section="gate-waiting"]')).toBeNull()
}

function the_workflow_output_group_is_last() {
  const groups = [...document.querySelectorAll('[data-execution-log-stream] > div > [data-log-group]')]
  const last = groups[groups.length - 1]
  expect(last?.getAttribute('data-log-group')).toBe('workflow-output')
  expect(last?.textContent).toContain('final output')
}

function stepGroup(key: string): Element | null {
  return document.querySelector(`[data-delegate-step="${key}"]`)
}

function jsonOk(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
}
