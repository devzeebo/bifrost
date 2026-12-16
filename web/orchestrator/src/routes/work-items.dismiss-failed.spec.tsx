import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, vi } from 'vitest'
import type { TrackedWorkItem } from '../workItems/types'
import { routeTree } from '../routeTree.gen'

const doneId = '44444444-4444-4444-4444-444444444444'
const failedOneId = '77777777-7777-7777-7777-777777777777'
const failedTwoId = '88888888-8888-8888-8888-888888888888'

type HideBody = { id?: string; expected?: { status?: string } }

let terminal: readonly TrackedWorkItem[] = []
let posts: string[] = []

const jsonResponse = (body: unknown): Response =>
  new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })

const openPage = async (
  onHide?: (body: HideBody) => Response | Promise<Response>,
): Promise<void> => {
  const pending: readonly TrackedWorkItem[] = []
  const active: readonly TrackedWorkItem[] = []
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
      if (url.includes('/hide-tracked-work-item') && method === 'POST') {
        posts.push('hide')
        const body = JSON.parse(String(init?.body ?? '{}')) as HideBody
        if (onHide !== undefined) {
          return await onHide(body)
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

describe('work items board dismiss all', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
    terminal = []
    posts = []
  })

  test('failed column dismiss all confirms and hides every failed item', async () => {
    terminal = [
      { id: doneId, status: 'succeeded', holderId: null },
      { id: failedOneId, status: 'failed', holderId: null },
      { id: failedTwoId, status: 'failed', holderId: null },
    ]
    const bodies: HideBody[] = []
    await openPage((body) => {
      bodies.push(body)
      return new Response(null, { status: 204 })
    })

    expect(await screen.findByText('77777777')).toBeInTheDocument()
    expect(screen.getByText('88888888')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Dismiss all' })).not.toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Dismiss all' }))
    const dialog = await screen.findByRole('dialog')
    expect(
      within(dialog).getByText('Dismiss all failed work items'),
    ).toBeInTheDocument()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(posts).toEqual([])

    fireEvent.click(screen.getByRole('button', { name: 'Dismiss all' }))
    const confirmDialog = await screen.findByRole('dialog')
    fireEvent.click(within(confirmDialog).getByRole('button', { name: 'Dismiss' }))

    await vi.waitFor(() => {
      expect(posts).toEqual(['hide', 'hide'])
    })
    expect(bodies.map((body) => body.id).sort()).toEqual([failedOneId, failedTwoId])
    await vi.waitFor(() => {
      expect(screen.queryByText('77777777')).not.toBeInTheDocument()
      expect(screen.queryByText('88888888')).not.toBeInTheDocument()
    })
    expect(screen.getByText('44444444')).toBeInTheDocument()
  })

  test('failed column dismiss all shows an error and keeps rows when a hide call fails', async () => {
    terminal = [
      { id: failedOneId, status: 'failed', holderId: null },
      { id: failedTwoId, status: 'failed', holderId: null },
    ]
    await openPage(async () => new Response(null, { status: 500 }))

    expect(await screen.findByText('77777777')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Dismiss all' }))
    const dialog = await screen.findByRole('dialog')
    fireEvent.click(within(dialog).getByRole('button', { name: 'Dismiss' }))

    await vi.waitFor(() => {
      expect(screen.getByText('Orchestrator returned 500')).toBeInTheDocument()
    })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.getByText('77777777')).toBeInTheDocument()
    expect(screen.getByText('88888888')).toBeInTheDocument()
  })
})
