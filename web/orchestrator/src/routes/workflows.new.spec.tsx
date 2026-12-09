import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { routeTree } from '../routeTree.gen'

describe('new workflow route', () => {
  withAspect(reset_page, reset_page)

  test('creating a workflow navigates without the unsaved changes prompt', {
    given: {
      a_new_workflow_page_with_a_renamed_draft,
    },
    when: {
      create_is_clicked,
    },
    then: {
      the_saved_workflow_page_is_shown,
      the_leave_prompt_was_not_shown,
    },
  })
})

type Context = {
  created: Record<string, unknown> | null
  router: ReturnType<typeof createTestRouter>
}

const createTestRouter = () =>
  createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: ['/workflows/new'] }),
  })

function reset_page(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.created = null
}

async function a_new_workflow_page_with_a_renamed_draft(this: Context) {
  const context = this
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      const method = init?.method ?? 'GET'
      if (url.includes('/create-workflow') && method === 'POST') {
        context.created = JSON.parse(String(init?.body ?? '{}')) as Record<string, unknown>
        return new Response(null, { status: 204 })
      }
      if (url.includes('/list-repositories')) {
        return jsonResponse({ items: [] })
      }
      if (url.includes('/get-workflow/') && context.created) {
        return jsonResponse({ ...context.created, version: 1 })
      }
      throw new Error(`unexpected fetch ${method} ${url}`)
    }),
  )

  this.router = createTestRouter()
  render(<RouterProvider router={this.router} />)
  await this.router.load()

  fireEvent.change(await screen.findByDisplayValue('Untitled workflow'), {
    target: { value: 'My workflow' },
  })
  fireEvent.change(await screen.findByLabelText('Repository'), {
    target: { value: 'git@example.com:flows.git' },
  })
  fireEvent.change(await screen.findByLabelText('Branch or tag'), { target: { value: 'main' } })
}

async function create_is_clicked() {
  fireEvent.click(await screen.findByRole('button', { name: 'Create' }))
}

async function the_saved_workflow_page_is_shown(this: Context) {
  await vi.waitFor(() => {
    expect(this.router.state.location.pathname).toBe(`/workflows/${this.created?.['id']}`)
  })
  expect(
    await screen.findByRole('button', { name: 'Save' }, { timeout: 4000 }),
  ).toBeInTheDocument()
}

function the_leave_prompt_was_not_shown() {
  expect(screen.queryByText('Leave editor')).not.toBeInTheDocument()
}

const jsonResponse = (body: unknown): Response =>
  new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
