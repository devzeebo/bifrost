import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { routeTree } from '../routeTree.gen'

describe('repositories route', () => {
  withAspect(reset_page, reset_page)

  test('registering a repository posts it and reloads the list', {
    given: {
      an_empty_repository_library,
    },
    when: {
      the_repositories_page_opens,
      a_repository_is_registered,
    },
    then: {
      the_register_command_was_posted,
      the_new_repository_is_listed,
    },
  })

  test('a blocked removal shows the reason', {
    given: {
      a_linked_repository_whose_removal_is_rejected,
    },
    when: {
      the_repositories_page_opens,
      removal_is_confirmed,
    },
    then: {
      the_rejection_reason_is_shown,
      the_repository_is_still_listed,
    },
  })

  test('a duplicate URL shows the reason in the form', {
    given: {
      registration_is_rejected_as_duplicate,
    },
    when: {
      the_repositories_page_opens,
      a_repository_is_registered,
    },
    then: {
      the_duplicate_reason_is_shown,
    },
  })
})

type Posted = { path: string; body: Record<string, unknown> }

type Context = {
  repositories: { id: string; name: string; url: string; defaultBranch: string }[]
  rejectRemove: string | null
  rejectRegister: string | null
  posted: Posted[]
  router: ReturnType<typeof createTestRouter>
}

const createTestRouter = () =>
  createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: ['/projects/repositories'] }),
  })

function reset_page(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.repositories = []
  this.rejectRemove = null
  this.rejectRegister = null
  this.posted = []
}

function an_empty_repository_library(this: Context) {
  this.repositories = []
}

function a_linked_repository_whose_removal_is_rejected(this: Context) {
  this.repositories = [
    { id: 'r1', name: 'Server', url: 'https://git.example.com/server.git', defaultBranch: 'main' },
  ]
  this.rejectRemove = 'Repository r1 is still linked to 1 project(s).'
}

function registration_is_rejected_as_duplicate(this: Context) {
  this.rejectRegister = "Repository URL 'https://git.example.com/dup.git' is already registered."
}

async function the_repositories_page_opens(this: Context) {
  const context = this
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      const method = init?.method ?? 'GET'
      if (method === 'POST') {
        const body = JSON.parse(String(init?.body ?? '{}')) as Record<string, unknown>
        context.posted.push({ path: url, body })
        if (url === '/remove-repository' && context.rejectRemove !== null) {
          return problem(context.rejectRemove)
        }
        if (url === '/register-repository') {
          if (context.rejectRegister !== null) {
            return problem(context.rejectRegister)
          }
          context.repositories.push({
            id: String(body['id']),
            name: String(body['name']),
            url: String(body['url']),
            defaultBranch: String(body['defaultBranch']),
          })
        }
        return new Response(null, { status: 204 })
      }
      if (url === '/list-repositories') {
        return new Response(JSON.stringify({ items: context.repositories }), { status: 200 })
      }
      throw new Error(`unexpected fetch ${method} ${url}`)
    }),
  )
  context.router = createTestRouter()
  render(<RouterProvider router={context.router} />)
  await context.router.load()
}

async function a_repository_is_registered() {
  await screen.findByRole('button', { name: 'Register repository' })
  fireEvent.click(screen.getByRole('button', { name: 'Register repository' }))
  fireEvent.change(await screen.findByLabelText('Name'), { target: { value: 'Docs' } })
  fireEvent.change(screen.getByLabelText('URL'), {
    target: { value: 'https://git.example.com/dup.git' },
  })
  fireEvent.click(screen.getByRole('button', { name: 'Register' }))
}

async function removal_is_confirmed() {
  await screen.findByText(/git.example.com\/server.git/)
  fireEvent.click(screen.getByRole('button', { name: 'Remove' }))
  fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Remove' }))
}

async function the_register_command_was_posted(this: Context) {
  await vi.waitFor(() => {
    expect(this.posted).toHaveLength(1)
  })
  expect(this.posted[0]?.path).toBe('/register-repository')
  expect(this.posted[0]?.body).toMatchObject({
    name: 'Docs',
    url: 'https://git.example.com/dup.git',
    defaultBranch: 'main',
  })
}

async function the_new_repository_is_listed() {
  expect(await screen.findByText(/https:\/\/git.example.com\/dup.git @ main/)).toBeInTheDocument()
}

async function the_rejection_reason_is_shown(this: Context) {
  expect(await screen.findByText(this.rejectRemove as string)).toBeInTheDocument()
}

function the_repository_is_still_listed() {
  expect(screen.getByText(/git.example.com\/server.git/)).toBeInTheDocument()
}

async function the_duplicate_reason_is_shown(this: Context) {
  expect(await screen.findByText(this.rejectRegister as string)).toBeInTheDocument()
}

const problem = (detail: string): Response =>
  new Response(JSON.stringify({ status: 400, title: 'Invalid command', detail }), {
    status: 400,
    headers: { 'content-type': 'application/json' },
  })
