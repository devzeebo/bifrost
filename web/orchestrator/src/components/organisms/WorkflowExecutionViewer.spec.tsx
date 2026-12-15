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

  test('selecting a node loads that node work item runs and auto-expands the latest run', {
    given: {
      a_snapshot_with_an_issued_node,
      child_runs_available,
    },
    when: {
      the_viewer_renders,
      the_issued_node_is_selected,
    },
    then: {
      the_child_run_is_visible,
      the_latest_run_details_are_automatically_expanded,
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
      no_runs_were_fetched,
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

async function the_child_run_is_visible() {
  await waitFor(() => {
    expect(screen.getByText(childRunId.slice(0, 8))).toBeTruthy()
  })
  expect(screen.getAllByText('script-node').length).toBeGreaterThan(0)
  expect(screen.getAllByText('succeeded').length).toBeGreaterThan(0)
}

async function the_latest_run_details_are_automatically_expanded() {
  expect((await screen.findAllByText('child run output')).length).toBeGreaterThan(0)
  expect(screen.getByText('Inputs')).toBeTruthy()
  expect(screen.getByText('Logs')).toBeTruthy()
  expect(screen.getByText('Outputs')).toBeTruthy()
}

function the_work_item_body_is_visible() {
  expect(screen.getByText('Work item body')).toBeTruthy()
  expect(screen.getByText(/"prompt": "build the bridge"/)).toBeTruthy()
  expect(screen.getByText(/"priority": 1/)).toBeTruthy()
}

function no_runs_were_fetched(this: Context) {
  expect(this.fetchMock).not.toHaveBeenCalled()
}

function jsonOk(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
}
