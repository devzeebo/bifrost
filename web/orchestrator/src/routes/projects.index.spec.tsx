import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { routeTree } from '../routeTree.gen'

describe('projects library route', () => {
  withAspect(reset_page, reset_page)

  test('archived projects are hidden until requested', {
    given: {
      an_active_and_an_archived_project,
    },
    when: {
      the_projects_page_opens,
      show_archived_is_checked,
    },
    then: {
      both_projects_are_listed,
      the_list_was_requested_with_archived_included,
    },
  })

  test('archiving confirms, posts, and reloads', {
    given: {
      an_active_and_an_archived_project,
    },
    when: {
      the_projects_page_opens,
      archive_is_confirmed_for_the_active_project,
    },
    then: {
      the_archive_command_was_posted,
    },
  })

  test('creating a project opens it', {
    given: {
      an_active_and_an_archived_project,
    },
    when: {
      the_projects_page_opens,
      a_project_is_created,
    },
    then: {
      the_create_command_was_posted,
      the_new_project_page_is_shown,
    },
  })

  test('a failed load shows the error', {
    given: {
      the_list_fails,
    },
    when: {
      the_projects_page_opens,
    },
    then: {
      the_error_is_shown,
    },
  })
})

type Posted = { path: string; body: Record<string, unknown> }

type Context = {
  listFails: boolean
  posted: Posted[]
  listBodies: Record<string, unknown>[]
  router: ReturnType<typeof createTestRouter>
}

const createTestRouter = () =>
  createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: ['/projects'] }),
  })

const active = { id: 'p1', name: 'Bifrost', description: '', isArchived: false, repositoryCount: 0 }
const archived = { id: 'p2', name: 'Legacy', description: '', isArchived: true, repositoryCount: 0 }

function reset_page(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.listFails = false
  this.posted = []
  this.listBodies = []
}

function an_active_and_an_archived_project(this: Context) {
  this.listFails = false
}

function the_list_fails(this: Context) {
  this.listFails = true
}

async function the_projects_page_opens(this: Context) {
  const context = this
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      const method = init?.method ?? 'GET'
      const body = JSON.parse(String(init?.body ?? '{}')) as Record<string, unknown>
      if (method === 'POST') {
        context.posted.push({ path: url, body })
        return new Response(null, { status: 204 })
      }
      if (url === '/list-projects') {
        if (context.listFails) {
          return new Response(JSON.stringify({ detail: 'Projects is down' }), { status: 500 })
        }
        context.listBodies.push(body)
        return json({ items: body['includeArchived'] === true ? [active, archived] : [active] })
      }
      if (url.startsWith('/get-project/')) {
        return json({
          id: url.split('/').pop(),
          name: 'Created',
          description: '',
          isArchived: false,
          repositoryIds: [],
        })
      }
      if (url === '/list-repositories') {
        return json({ items: [] })
      }
      if (url === '/list-secrets') {
        return json({ items: [] })
      }
      throw new Error(`unexpected fetch ${method} ${url}`)
    }),
  )
  context.router = createTestRouter()
  render(<RouterProvider router={context.router} />)
  await context.router.load()
}

async function show_archived_is_checked() {
  await screen.findByText('Bifrost')
  fireEvent.click(screen.getByLabelText('Show archived'))
}

async function archive_is_confirmed_for_the_active_project() {
  await screen.findByText('Bifrost')
  fireEvent.click(screen.getByRole('button', { name: 'Archive' }))
  fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Archive' }))
}

async function a_project_is_created() {
  await screen.findByText('Bifrost')
  fireEvent.click(screen.getByRole('button', { name: 'New project' }))
  fireEvent.change(await screen.findByLabelText('Name'), { target: { value: ' Created ' } })
  fireEvent.click(screen.getByRole('button', { name: 'Create project' }))
}

async function both_projects_are_listed() {
  expect(await screen.findByText('Legacy')).toBeInTheDocument()
  expect(screen.getByText('Bifrost')).toBeInTheDocument()
  expect(screen.getByText('Archived')).toBeInTheDocument()
}

function the_list_was_requested_with_archived_included(this: Context) {
  expect(this.listBodies[0]).toEqual({ includeArchived: false })
  expect(this.listBodies.at(-1)).toEqual({ includeArchived: true })
}

async function the_archive_command_was_posted(this: Context) {
  await vi.waitFor(() => {
    expect(this.posted).toEqual([{ path: '/archive-project', body: { id: 'p1' } }])
  })
  await vi.waitFor(() => {
    expect(this.listBodies.length).toBeGreaterThan(1)
  })
}

async function the_create_command_was_posted(this: Context) {
  await vi.waitFor(() => {
    expect(this.posted).toHaveLength(1)
  })
  expect(this.posted[0]?.path).toBe('/create-project')
  expect(this.posted[0]?.body).toMatchObject({ name: 'Created', description: '' })
}

async function the_new_project_page_is_shown(this: Context) {
  await vi.waitFor(() => {
    expect(this.router.state.location.pathname).toBe(`/projects/${this.posted[0]?.body['id']}`)
  })
  expect(await screen.findByRole('button', { name: 'Archive project' })).toBeInTheDocument()
}

async function the_error_is_shown() {
  expect(await screen.findByText('Projects is down')).toBeInTheDocument()
}

const json = (body: unknown): Response =>
  new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
