import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import type { TrackedWorkItem } from '../workItems/types'
import { routeTree } from '../routeTree.gen'

const pendingId = '11111111-1111-1111-1111-111111111111'
const pausedId = '22222222-2222-2222-2222-222222222222'
const progressId = '33333333-3333-3333-3333-333333333333'
const doneId = '44444444-4444-4444-4444-444444444444'
const failedId = '55555555-5555-5555-5555-555555555555'
const canceledId = '66666666-6666-6666-6666-666666666666'
const workflowId = 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee'

describe('work items route', () => {
  withAspect(reset_page, reset_page)

  test('board columns show pending paused in-progress done and failed', {
    given: {
      a_full_board,
    },
    when: {
      the_work_items_page_opens,
    },
    then: {
      board_columns_are_populated,
      canceled_is_not_on_the_board,
    },
  })

  test('canceled subtab lists canceled items only', {
    given: {
      a_full_board,
    },
    when: {
      the_work_items_page_opens,
      the_canceled_tab_is_opened,
    },
    then: {
      canceled_item_is_listed,
      board_is_hidden,
    },
  })

  test('create workflow work item form attaches', {
    given: {
      an_empty_board,
      a_workflow_library,
    },
    when: {
      the_work_items_page_opens,
      the_create_form_is_opened,
      a_workflow_work_item_is_submitted,
    },
    then: {
      attach_was_posted,
      the_submitted_link_is_shown,
    },
  })

  test('done column hide confirms and removes the item', {
    given: {
      a_full_board,
    },
    when: {
      the_work_items_page_opens,
      hide_is_clicked_for_done_item,
      hide_is_confirmed,
    },
    then: {
      hide_was_posted,
      done_item_is_gone,
    },
  })
})

type Context = {
  pending: readonly TrackedWorkItem[]
  active: readonly TrackedWorkItem[]
  terminal: readonly TrackedWorkItem[]
  workflows: readonly { id: string; name: string }[]
  posts: string[]
}

function reset_page(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.pending = []
  this.active = []
  this.terminal = []
  this.workflows = []
  this.posts = []
}

function an_empty_board(this: Context) {
  this.pending = []
  this.active = []
  this.terminal = []
}

function a_workflow_library(this: Context) {
  this.workflows = [{ id: workflowId, name: 'bdd workflow' }]
}

function a_full_board(this: Context) {
  this.pending = [{ id: pendingId, status: 'pending', holderId: null }]
  this.active = [
    { id: pausedId, status: 'needs-attention', holderId: workflowId },
    { id: progressId, status: 'executing', holderId: null },
  ]
  this.terminal = [
    { id: doneId, status: 'succeeded', holderId: null },
    { id: failedId, status: 'failed', holderId: null },
    { id: canceledId, status: 'canceled', holderId: null },
  ]
}

async function the_work_items_page_opens(this: Context) {
  const pending = this.pending
  const active = this.active
  const terminal = this.terminal
  const workflows = this.workflows
  const context = this
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      const method = init?.method ?? 'GET'
      if (url.includes('/list-pending-tracked-work-items')) {
        return jsonResponse({ items: pending })
      }
      if (url.includes('/list-active-tracked-work-items')) {
        return jsonResponse({ items: active })
      }
      if (url.includes('/list-terminal-tracked-work-items')) {
        return jsonResponse({ items: terminal })
      }
      if (url.includes('/list-workflows')) {
        return jsonResponse({ items: workflows })
      }
      if (url.includes('/create-attached-work-item') && method === 'POST') {
        context.posts.push('attach')
        return new Response(null, { status: 204 })
      }
      if (url.includes('/create-tracked-work-item') && method === 'POST') {
        context.posts.push('track')
        return new Response(null, { status: 204 })
      }
      if (url.includes('/hide-tracked-work-item') && method === 'POST') {
        context.posts.push('hide')
        const body = JSON.parse(String(init?.body ?? '{}')) as { id?: string }
        if (body.id !== undefined) {
          context.terminal = context.terminal.filter((item) => item.id !== body.id)
        }
        return new Response(null, { status: 204 })
      }
      throw new Error(`unexpected fetch ${method} ${url}`)
    }),
  )

  const router = createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: ['/work-items'] }),
  })
  render(<RouterProvider router={router} />)
  await router.load()
}

async function the_canceled_tab_is_opened() {
  fireEvent.click(await screen.findByRole('button', { name: 'Canceled' }))
}

async function the_create_form_is_opened() {
  fireEvent.click(await screen.findByRole('button', { name: 'Create workflow work item' }))
  expect(await screen.findByText('Workflow work item')).toBeInTheDocument()
}

async function a_workflow_work_item_is_submitted() {
  fireEvent.click(await screen.findByRole('button', { name: 'Submit' }))
}

async function attach_was_posted(this: Context) {
  await vi.waitFor(() => {
    expect(this.posts).toEqual(['attach'])
  })
}

async function the_submitted_link_is_shown() {
  expect(await screen.findByText(/Submitted/)).toBeInTheDocument()
  expect(screen.queryByText('Workflow work item')).not.toBeInTheDocument()
}

async function board_columns_are_populated() {
  expect(await screen.findByText('Pending')).toBeInTheDocument()
  expect(screen.getByText('Paused')).toBeInTheDocument()
  expect(screen.getByText('In progress')).toBeInTheDocument()
  expect(screen.getByText('Done')).toBeInTheDocument()
  expect(screen.getByText('Failed')).toBeInTheDocument()
  expect(screen.getByText('11111111')).toBeInTheDocument()
  expect(screen.getByText('22222222')).toBeInTheDocument()
  expect(screen.getByText('33333333')).toBeInTheDocument()
  expect(screen.getByText('44444444')).toBeInTheDocument()
  expect(screen.getByText('55555555')).toBeInTheDocument()
}

async function canceled_is_not_on_the_board() {
  expect(screen.queryByText('66666666')).not.toBeInTheDocument()
}

async function canceled_item_is_listed() {
  expect(await screen.findByText('66666666')).toBeInTheDocument()
  expect(screen.queryByText('11111111')).not.toBeInTheDocument()
}

async function board_is_hidden() {
  expect(screen.queryByText('In progress')).not.toBeInTheDocument()
}

async function hide_is_clicked_for_done_item() {
  const hideButtons = await screen.findAllByRole('button', { name: 'Hide' })
  expect(hideButtons).toHaveLength(1)
  fireEvent.click(hideButtons[0]!)
  expect(await screen.findByRole('dialog')).toBeInTheDocument()
}

async function hide_is_confirmed() {
  const dialog = await screen.findByRole('dialog')
  fireEvent.click(within(dialog).getByRole('button', { name: 'Hide' }))
}

async function hide_was_posted(this: Context) {
  await vi.waitFor(() => {
    expect(this.posts).toEqual(['hide'])
  })
}

async function done_item_is_gone() {
  await vi.waitFor(() => {
    expect(screen.queryByText('44444444')).not.toBeInTheDocument()
  })
  expect(screen.getByText('55555555')).toBeInTheDocument()
}

const jsonResponse = (body: unknown): Response =>
  new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
