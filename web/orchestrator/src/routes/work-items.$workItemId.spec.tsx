import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { routeTree } from '../routeTree.gen'
import type { TrackedWorkItem, WorkItemRun } from '../workItems/types'

const workItemId = '11111111-1111-1111-1111-111111111111'
const runId = '22222222-2222-2222-2222-222222222222'

describe('work item detail route', () => {
  withAspect(reset_page, reset_page)

  test('shows item status and runs', {
    given: {
      a_claimed_work_item_with_a_run,
    },
    when: {
      the_detail_page_opens,
    },
    then: {
      the_item_and_run_are_visible,
      cancel_and_release_are_available,
    },
  })

  test('cancel posts and refreshes', {
    given: {
      a_claimed_work_item_with_a_run,
    },
    when: {
      the_detail_page_opens,
      cancel_is_confirmed,
    },
    then: {
      cancel_was_posted,
      the_item_shows_canceled,
    },
  })

  test('release posts and refreshes', {
    given: {
      a_claimed_work_item_with_a_run,
    },
    when: {
      the_detail_page_opens,
      release_is_confirmed,
    },
    then: {
      release_was_posted,
      the_item_shows_pending,
    },
  })

  test('workflow root shows graph and loads child runs on node select', {
    given: {
      an_attached_workflow_root_with_node_execution,
    },
    when: {
      the_detail_page_opens,
      the_child_node_is_selected,
    },
    then: {
      the_workflow_graph_is_visible,
      the_child_run_is_visible,
    },
  })

  test('workflow root shows work item body when work item node is selected', {
    given: {
      an_attached_workflow_root_with_node_execution,
    },
    when: {
      the_detail_page_opens,
      the_work_item_node_is_selected,
    },
    then: {
      the_work_item_body_is_visible,
    },
  })

  test('delegate root shows steps, routing reasons, and sub work item links', {
    given: {
      a_delegate_root_running_its_second_step,
    },
    when: {
      the_detail_page_opens,
    },
    then: {
      the_delegate_steps_are_visible,
      the_routing_reason_is_visible,
      the_sub_work_items_are_linked,
    },
  })

  test('selecting a delegate node focuses its step group', {
    given: {
      a_delegate_root_running_its_second_step,
    },
    when: {
      the_detail_page_opens,
      the_review_node_is_selected,
    },
    then: {
      the_review_step_group_is_focused,
    },
  })
})

const childWorkItemId = '33333333-3333-3333-3333-333333333333'
const childNodeId = '44444444-4444-4444-4444-444444444444'
const childRunId = '55555555-5555-5555-5555-555555555555'
const workflowId = '66666666-6666-6666-6666-666666666666'

type Context = {
  item: TrackedWorkItem
  runs: readonly WorkItemRun[]
  posts: string[]
  ledgerData: unknown
  ledgerMetadata: Record<string, unknown>
  childRuns: readonly WorkItemRun[]
  listWorkItems: readonly { id: string }[]
  childLedger: Record<string, unknown>
  childTracked: TrackedWorkItem | null
}

function reset_page(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.item = {
    id: workItemId,
    status: 'claimed',
    holderId: 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
  }
  this.runs = [
    {
      id: runId,
      workItemId,
      position: 1,
      createdAt: '2026-11-09T12:00:00Z',
      outcome: null,
      outcomeReason: null,
    },
  ]
  this.posts = []
  this.ledgerData = {}
  this.ledgerMetadata = {}
  this.childRuns = []
  this.listWorkItems = []
  this.childLedger = {}
  this.childTracked = null
}

function a_claimed_work_item_with_a_run(this: Context) {
  this.item = {
    id: workItemId,
    status: 'claimed',
    holderId: 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
  }
  this.runs = [
    {
      id: runId,
      workItemId,
      position: 1,
      createdAt: '2026-11-09T12:00:00Z',
      outcome: null,
      outcomeReason: null,
    },
  ]
}

function an_attached_workflow_root_with_node_execution(this: Context) {
  this.item = {
    id: workItemId,
    status: 'executing',
    holderId: null,
  }
  this.runs = []
  this.ledgerData = { title: 'fix login' }
  this.ledgerMetadata = {
    workflowId,
    workflowSnapshot: {
      id: workflowId,
      name: 'demo',
      version: 1,
      nodes: [
        {
          id: 'input',
          name: 'Work item',
          position: { x: 40, y: 40 },
          inputs: [],
          outputs: [{ id: 'out', name: 'work item', schema: 'unknown' }],
          definition: { style: 'work-item-input', spec: { inputSchema: 'unknown' } },
        },
        {
          id: childNodeId,
          name: 'script-node',
          position: { x: 280, y: 40 },
          inputs: [{ id: 'in', name: 'in', schema: 'unknown' }],
          outputs: [{ id: 'nout', name: 'out', schema: 'unknown' }],
          definition: { style: 'script', spec: {} },
        },
      ],
      connections: [{ id: 'c1', outputPortId: 'out', inputPortId: 'in' }],
    },
  }
  this.listWorkItems = [{ id: childWorkItemId }]
  this.childLedger = {
    id: childWorkItemId,
    status: 'succeeded',
    metadata: {
      workflowId,
      rootWorkItemId: workItemId,
      nodeId: childNodeId,
      nodeName: 'script-node',
    },
  }
  this.childTracked = {
    id: childWorkItemId,
    status: 'succeeded',
    holderId: null,
  }
  this.childRuns = [
    {
      id: childRunId,
      workItemId: childWorkItemId,
      position: 1,
      createdAt: '2026-11-09T12:30:00Z',
      outcome: 'succeeded',
      outcomeReason: null,
    },
  ]
}

const reviewSubWorkItemId = '77777777-7777-7777-7777-777777777777'
const fixSubWorkItemId = '88888888-8888-8888-8888-888888888888'

function a_delegate_root_running_its_second_step(this: Context) {
  this.item = { id: workItemId, status: 'executing', holderId: null }
  this.runs = []
  this.ledgerData = { pr: 1 }
  const port = (id: string, name: string) => ({ id, name, schema: 'unknown' })
  this.ledgerMetadata = {
    delegateWorkflowId: workflowId,
    delegateWorkflowSnapshot: {
      id: workflowId,
      name: 'review loop',
      version: 1,
      nodes: [
        {
          id: 'entry',
          name: 'Work item',
          position: { x: 40, y: 40 },
          inputs: [],
          outputs: [port('entry-out', 'work item')],
          definition: { style: 'work-item-input', spec: { inputSchema: 'unknown' } },
        },
        {
          id: 'review',
          name: 'Review',
          position: { x: 280, y: 40 },
          inputs: [port('review-in', 'in'), port('review-in2', 'in2')],
          outputs: [port('review-out', 'out')],
          definition: { style: 'execute-workflow', spec: { workflowId: 'wf-review' } },
        },
        {
          id: 'fix',
          name: 'Fix',
          position: { x: 520, y: 40 },
          inputs: [port('fix-in', 'in')],
          outputs: [port('fix-out', 'out')],
          definition: { style: 'execute-workflow', spec: { workflowId: 'wf-fix' } },
        },
      ],
      connections: [
        { id: 'c1', outputPortId: 'entry-out', inputPortId: 'review-in' },
        { id: 'c2', outputPortId: 'review-out', inputPortId: 'fix-in' },
        { id: 'c3', outputPortId: 'fix-out', inputPortId: 'review-in2' },
      ],
    },
    delegateExecutionState: {
      currentNodeId: 'review',
      activeNodeId: 'fix',
      activeSubWorkItemId: fixSubWorkItemId,
      activeWorkItem: { data: { notes: 'tighten tests' } },
      activeDecision: { workflow: 'wf-fix', reasoning: 'The reviewer requested changes.' },
      steps: [
        {
          index: 0,
          nodeId: 'review',
          nodeName: 'Review',
          workflowId: 'wf-review',
          subWorkItemId: reviewSubWorkItemId,
          input: { data: { pr: 1 } },
          output: { data: { approved: false } },
        },
      ],
    },
  }
}

async function the_detail_page_opens(this: Context) {
  const context = this
  vi.spyOn(window, 'confirm').mockReturnValue(true)
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      const method = init?.method ?? 'GET'
      if (url.includes('/get-tracked-work-item/')) {
        return jsonResponse(context.item)
      }
      if (url.includes(`/get-work-item/${childWorkItemId}`)) {
        return jsonResponse({
          ...context.childLedger,
          data: {},
          relationships: [],
          isDeleted: false,
        })
      }
      if (url.includes('/get-work-item/')) {
        return jsonResponse({
          id: context.item.id,
          status: context.item.status,
          data: context.ledgerData,
          metadata: context.ledgerMetadata,
          relationships: [],
          isDeleted: false,
        })
      }
      if (url.includes(`/get-tracked-work-item/${childWorkItemId}`)) {
        return jsonResponse(context.childTracked)
      }
      if (url.includes('/list-work-items')) {
        return jsonResponse({ items: context.listWorkItems })
      }
      if (url.includes('/get-workflow/')) {
        return jsonResponse({
          id: workflowId,
          name: 'demo',
          version: 1,
          nodes: [],
          connections: [],
        })
      }
      if (url.includes('/list-runs-for-work-item')) {
        const body = JSON.parse(String(init?.body ?? '{}')) as { workItemId?: string }
        if (body.workItemId === childWorkItemId) {
          return jsonResponse({ items: context.childRuns })
        }
        return jsonResponse({ items: context.runs })
      }
      if (url.includes(`/get-run/${childRunId}`)) {
        return jsonResponse({
          id: childRunId,
          workItemId: childWorkItemId,
          position: 1,
          createdAt: '2026-11-09T12:30:00Z',
          outcome: 'succeeded',
          outcomeReason: null,
          data: {
            execution: {
              style: 'script',
              exitCode: 0,
              stdout: 'script done',
              stderr: '',
              transcriptTruncated: false,
            },
          },
          metadata: {},
        })
      }
      if (url.includes('/cancel-tracked-work-item') && method === 'POST') {
        context.posts.push('cancel')
        context.item = { ...context.item, status: 'canceled', holderId: null }
        return new Response(null, { status: 204 })
      }
      if (url.includes('/release-tracked-work-item') && method === 'POST') {
        context.posts.push('release')
        context.item = { ...context.item, status: 'pending', holderId: null }
        return new Response(null, { status: 204 })
      }
      throw new Error(`unexpected fetch ${method} ${url}`)
    }),
  )

  const router = createRouter({
    routeTree,
    history: createMemoryHistory({
      initialEntries: [`/work-items/${workItemId}`],
    }),
  })
  render(<RouterProvider router={router} />)
  await router.load()
}

async function cancel_is_confirmed() {
  fireEvent.click(await screen.findByRole('button', { name: 'Cancel' }))
  const dialog = await screen.findByRole('dialog')
  fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel work item' }))
}

async function release_is_confirmed() {
  fireEvent.click(await screen.findByRole('button', { name: 'Release' }))
  const dialog = await screen.findByRole('dialog')
  fireEvent.click(within(dialog).getByRole('button', { name: 'Release' }))
}

async function the_item_and_run_are_visible() {
  expect(await screen.findByText('11111111')).toBeInTheDocument()
  expect(screen.getAllByText('claimed').length).toBeGreaterThan(0)
  expect(screen.getByText('22222222')).toBeInTheDocument()
}

async function cancel_and_release_are_available() {
  expect(await screen.findByRole('button', { name: 'Cancel' })).toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Release' })).toBeInTheDocument()
}

async function cancel_was_posted(this: Context) {
  await vi.waitFor(() => {
    expect(this.posts).toContain('cancel')
  })
}

async function release_was_posted(this: Context) {
  await vi.waitFor(() => {
    expect(this.posts).toContain('release')
  })
}

async function the_item_shows_canceled() {
  await vi.waitFor(() => {
    expect(screen.getAllByText('canceled').length).toBeGreaterThan(0)
  })
  expect(screen.queryByRole('button', { name: 'Cancel' })).not.toBeInTheDocument()
}

async function the_item_shows_pending() {
  await vi.waitFor(() => {
    expect(screen.getAllByText('pending').length).toBeGreaterThan(0)
  })
  expect(screen.queryByRole('button', { name: 'Release' })).not.toBeInTheDocument()
}

async function the_child_node_is_selected() {
  await screen.findByText('Workflow execution')
  const node = document.querySelector(`[data-workflow-node="${childNodeId}"]`)
  expect(node).not.toBeNull()
  fireEvent.pointerDown(node!)
}

async function the_workflow_graph_is_visible() {
  expect(await screen.findByText('Workflow execution')).toBeInTheDocument()
  expect(screen.getAllByText('script-node').length).toBeGreaterThan(0)
}

async function the_child_run_is_visible() {
  await vi.waitFor(() => {
    expect(screen.getByText(childRunId.slice(0, 8))).toBeInTheDocument()
  })
  expect(await screen.findByText('script done')).toBeInTheDocument()
}

async function the_work_item_node_is_selected() {
  await screen.findByText('Workflow execution')
  const node = document.querySelector('[data-workflow-node="input"]')
  expect(node).not.toBeNull()
  fireEvent.pointerDown(node!)
}

async function the_work_item_body_is_visible() {
  await waitFor(() => {
    const body = document.querySelector('[data-log-group="input"] [data-log-section="body"]')
    expect(body?.textContent).toContain('"title": "fix login"')
  })
}

async function the_delegate_steps_are_visible() {
  expect(await screen.findByText('Delegate workflow execution')).toBeInTheDocument()
  expect(document.querySelectorAll('[data-delegate-step]')).toHaveLength(2)
  expect(screen.getByText('completed')).toBeInTheDocument()
  expect(screen.getByText('running')).toBeInTheDocument()
}

async function the_routing_reason_is_visible() {
  expect(await screen.findByText('The reviewer requested changes.')).toBeInTheDocument()
}

async function the_sub_work_items_are_linked() {
  await screen.findByText('Delegate workflow execution')
  const hrefs = Array.from(document.querySelectorAll('[data-delegate-step] a')).map((link) =>
    link.getAttribute('href'),
  )
  expect(hrefs).toEqual([
    `/work-items/${reviewSubWorkItemId}`,
    `/work-items/${fixSubWorkItemId}`,
  ])
}

async function the_review_node_is_selected() {
  await screen.findByText('Delegate workflow execution')
  const node = document.querySelector('[data-workflow-node="review"]')
  expect(node).not.toBeNull()
  fireEvent.pointerDown(node!)
}

async function the_review_step_group_is_focused() {
  await vi.waitFor(() => {
    const review = document.querySelector('[data-delegate-step="step-0"]')
    expect(review?.className).toContain('border-signal')
  })
  const fix = document.querySelector('[data-delegate-step="active"]')
  expect(fix?.className).not.toContain('border-signal')
  expect(document.querySelectorAll('[data-delegate-step]')).toHaveLength(2)
}

const jsonResponse = (body: unknown): Response =>
  new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
