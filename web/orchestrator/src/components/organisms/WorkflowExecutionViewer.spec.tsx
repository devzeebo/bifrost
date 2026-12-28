import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import type { NodeExecutionRow, WorkflowSnapshotGraph } from '../../workItems/nodeExecutions'
import type { WorkItemRun } from '../../workItems/types'
import { WorkflowExecutionViewer } from './WorkflowExecutionViewer'

const rootWorkItemId = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'
const childWorkItemId = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb'
const nodeId = '11111111-1111-1111-1111-111111111111'
const childRunId = '22222222-2222-2222-2222-222222222222'

describe('WorkflowExecutionViewer', () => {
  withAspect(reset, reset)

  test('the log stream shows inputs, runs, and outputs for each issued node', {
    given: {
      a_snapshot_with_an_issued_node,
      the_issued_node_has_inputs_and_outputs,
      child_runs_available,
    },
    when: {
      the_viewer_renders,
    },
    then: {
      the_log_stream_shows_the_child_run_output,
      the_log_stream_shows_the_issued_inputs,
      the_log_stream_shows_the_produced_outputs,
    },
  })

  test('selecting an issued node focuses its log stream group', {
    given: {
      a_snapshot_with_an_issued_node,
      child_runs_available,
    },
    when: {
      the_viewer_renders,
      the_issued_node_is_selected,
    },
    then: {
      the_issued_node_group_is_focused,
      the_log_stream_shows_the_child_run_output,
    },
  })

  test('selecting the work item node displays the work item body', {
    given: {
      a_snapshot_with_an_issued_node,
      a_root_work_item_body,
    },
    when: {
      the_viewer_renders,
      the_work_item_node_is_selected,
    },
    then: {
      the_work_item_body_is_visible,
      the_root_work_item_runs_were_not_fetched,
    },
  })
})

type Context = {
  snapshot: WorkflowSnapshotGraph
  nodeExecutions: readonly NodeExecutionRow[]
  childRuns: readonly WorkItemRun[]
  rootWorkItemData: unknown
  fetchMock: ReturnType<typeof vi.fn>
}

function reset(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.nodeExecutions = []
  this.childRuns = []
  this.rootWorkItemData = null
  this.fetchMock = vi.fn()
  vi.stubGlobal('fetch', this.fetchMock)
}

function a_snapshot_with_an_issued_node(this: Context) {
  this.snapshot = {
    id: 'wf',
    name: 'demo',
    version: 1,
    nodes: [
      {
        id: 'input',
        name: 'Work item',
        style: 'work-item-input',
        position: { x: 40, y: 40 },
        inputs: [],
        outputs: [{ id: 'out', name: 'work item', schema: 'unknown' }],
        definitionSpec: null,
      },
      {
        id: nodeId,
        name: 'script-node',
        style: 'script',
        position: { x: 280, y: 40 },
        inputs: [{ id: 'in', name: 'in', schema: 'unknown' }],
        outputs: [{ id: 'nout', name: 'out', schema: 'unknown' }],
        definitionSpec: null,
      },
    ],
    connections: [
      {
        id: 'c1',
        outputPortId: 'out',
        inputPortId: 'in',
      },
    ],
  }
  this.nodeExecutions = [
    {
      workItemId: childWorkItemId,
      nodeId,
      nodeName: 'script-node',
      face: 'succeeded',
      status: 'succeeded',
      issuedInputs: null,
      producedOutputs: null,
      failureReason: null,
      holderId: null,
      waitingOn: [],
    },
  ]
}

function child_runs_available(this: Context) {
  this.childRuns = [
    {
      id: childRunId,
      workItemId: childWorkItemId,
      position: 1,
      createdAt: '2026-11-09T12:00:00Z',
      outcome: 'succeeded',
      outcomeReason: null,
    },
  ]
  this.fetchMock.mockImplementation(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
    if (url.includes('/list-runs-for-work-item')) {
      const body = JSON.parse(String(init?.body ?? '{}')) as { workItemId?: string }
      if (body.workItemId === childWorkItemId) {
        return jsonOk({ items: this.childRuns })
      }
      return jsonOk({ items: [] })
    }
    if (url.includes(`/get-run/${childRunId}`)) {
      return jsonOk({
        id: childRunId,
        workItemId: childWorkItemId,
        position: 1,
        createdAt: '2026-11-09T12:00:00Z',
        outcome: 'succeeded',
        outcomeReason: null,
        data: {
          execution: {
            style: 'script',
            exitCode: 0,
            stdout: 'child run output',
            stderr: '',
            transcriptTruncated: false,
          },
        },
        metadata: {},
      })
    }
    throw new Error(`unexpected fetch ${url}`)
  })
}

function the_issued_node_has_inputs_and_outputs(this: Context) {
  this.nodeExecutions = this.nodeExecutions.map((row) => ({
    ...row,
    issuedInputs: { in: { portName: 'in', value: 'issued input value' } },
    producedOutputs: { nout: 'produced output value' },
  }))
}

function a_root_work_item_body(this: Context) {
  this.rootWorkItemData = {
    prompt: 'build the bridge',
    priority: 1,
  }
}

function the_viewer_renders(this: Context) {
  render(
    <WorkflowExecutionViewer
      rootWorkItemId={rootWorkItemId}
      rootWorkItemData={this.rootWorkItemData}
      snapshot={this.snapshot}
      nodeExecutions={this.nodeExecutions}
    />,
  )
}

function the_issued_node_is_selected() {
  const node = document.querySelector(`[data-workflow-node="${nodeId}"]`)
  expect(node).not.toBeNull()
  fireEvent.pointerDown(node!)
}

function the_work_item_node_is_selected() {
  const node = document.querySelector('[data-workflow-node="input"]')
  expect(node).not.toBeNull()
  fireEvent.pointerDown(node!)
}

async function the_log_stream_shows_the_child_run_output() {
  await waitFor(() => {
    const group = document.querySelector(`[data-log-group="${nodeId}"]`)
    expect(group?.textContent).toContain('child run output')
  })
}

function the_log_stream_shows_the_issued_inputs() {
  const inputs = logGroup()?.querySelector('[data-log-section="inputs"]')
  expect(inputs?.textContent).toContain('"in": "issued input value"')
}

function the_log_stream_shows_the_produced_outputs() {
  const outputs = logGroup()?.querySelector('[data-log-section="outputs"]')
  expect(outputs?.textContent).toContain('"out": "produced output value"')
}

function the_issued_node_group_is_focused() {
  expect(logGroup()?.className).toContain('border-signal')
}

function logGroup(): Element | null {
  return document.querySelector(`[data-log-group="${nodeId}"]`)
}

function the_work_item_body_is_visible() {
  const group = document.querySelector('[data-log-group="input"]')
  expect(group?.className).toContain('border-signal')
  const body = group?.querySelector('[data-log-section="body"]')
  expect(body?.textContent).toContain('"prompt": "build the bridge"')
  expect(body?.textContent).toContain('"priority": 1')
}

function the_root_work_item_runs_were_not_fetched(this: Context) {
  const rootFetches = this.fetchMock.mock.calls.filter(([, init]) =>
    String((init as RequestInit | undefined)?.body ?? '').includes(rootWorkItemId),
  )
  expect(rootFetches).toEqual([])
}

function jsonOk(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
}
