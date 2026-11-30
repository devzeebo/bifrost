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

  test('selecting a node loads that node work item runs', {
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
    },
  })
})

type Context = {
  snapshot: WorkflowSnapshotGraph
  nodeExecutions: readonly NodeExecutionRow[]
  childRuns: readonly WorkItemRun[]
  fetchMock: ReturnType<typeof vi.fn>
}

function reset(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.nodeExecutions = []
  this.childRuns = []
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
        outputs: [{ id: 'out', name: 'work item', schema: true }],
        definitionSpec: null,
      },
      {
        id: nodeId,
        name: 'script-node',
        style: 'script',
        position: { x: 280, y: 40 },
        inputs: [{ id: 'in', name: 'in', schema: true }],
        outputs: [{ id: 'nout', name: 'out', schema: true }],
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
    throw new Error(`unexpected fetch ${url}`)
  })
}

function the_viewer_renders(this: Context) {
  render(
    <WorkflowExecutionViewer
      rootWorkItemId={rootWorkItemId}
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

async function the_child_run_is_visible() {
  await waitFor(() => {
    expect(screen.getByText(childRunId.slice(0, 8))).toBeTruthy()
  })
  expect(screen.getAllByText('script-node').length).toBeGreaterThan(0)
  expect(screen.getAllByText('succeeded').length).toBeGreaterThan(0)
}

function jsonOk(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
}
