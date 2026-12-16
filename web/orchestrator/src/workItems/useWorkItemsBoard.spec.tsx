import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, vi } from 'vitest'
import { useWorkItemsBoard } from './useWorkItemsBoard'
import type { WorkItemsBoardState } from './useWorkItemsBoard'
import type { TrackedWorkItem } from './types'

const failedOneId = '77777777-7777-7777-7777-777777777777'
const failedTwoId = '88888888-8888-8888-8888-888888888888'
const doneId = '44444444-4444-4444-4444-444444444444'

type HideBody = { id?: string; expected?: { status?: string } }

const jsonResponse = (body: unknown): Response =>
  new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })

const stubBoardFetch = (
  terminal: readonly TrackedWorkItem[],
  onHide?: (body: HideBody) => Promise<Response>,
): { bodies: HideBody[] } => {
  const bodies: HideBody[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      const method = init?.method ?? 'GET'
      if (url.includes('/list-pending-tracked-work-items')) {
        return jsonResponse({ items: [] })
      }
      if (url.includes('/list-active-tracked-work-items')) {
        return jsonResponse({ items: [] })
      }
      if (url.includes('/list-terminal-tracked-work-items')) {
        return jsonResponse({ items: terminal })
      }
      if (url.includes('/hide-tracked-work-item') && method === 'POST') {
        const body = JSON.parse(String(init?.body ?? '{}')) as HideBody
        bodies.push(body)
        if (onHide !== undefined) {
          return await onHide(body)
        }
        return new Response(null, { status: 204 })
      }
      throw new Error(`unexpected fetch ${method} ${url}`)
    }),
  )
  return { bodies }
}

const BoardHarness = ({ onError }: { readonly onError: (error: unknown) => void }) => {
  const board: WorkItemsBoardState = useWorkItemsBoard()
  return (
    <div>
      <ul>
        {board.failed.map((item) => (
          <li key={item.id}>{item.id}</li>
        ))}
      </ul>
      <button
        type="button"
        onClick={() => {
          board.dismissFailed().catch(onError)
        }}
      >
        Dismiss all
      </button>
    </div>
  )
}

describe('useWorkItemsBoard dismissFailed', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
  })

  test('posts one hide per failed item and empties the failed column', async () => {
    const { bodies } = stubBoardFetch([
      { id: doneId, status: 'succeeded', holderId: null },
      { id: failedOneId, status: 'failed', holderId: null },
      { id: failedTwoId, status: 'failed', holderId: null },
    ])
    render(<BoardHarness onError={vi.fn()} />)

    expect(await screen.findByText(failedOneId)).toBeInTheDocument()
    expect(screen.getByText(failedTwoId)).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Dismiss all' }))

    await vi.waitFor(() => {
      expect(bodies).toHaveLength(2)
    })
    expect(bodies.map((body) => body.id).sort()).toEqual([failedOneId, failedTwoId])
    expect(bodies.every((body) => body.expected?.status === 'failed')).toBe(true)
    await vi.waitFor(() => {
      expect(screen.queryByText(failedOneId)).not.toBeInTheDocument()
      expect(screen.queryByText(failedTwoId)).not.toBeInTheDocument()
    })
  })

  test('clears the failed column optimistically before the hide calls resolve', async () => {
    let release!: () => void
    const gate = new Promise<void>((resolve) => {
      release = resolve
    })
    stubBoardFetch(
      [
        { id: failedOneId, status: 'failed', holderId: null },
        { id: failedTwoId, status: 'failed', holderId: null },
      ],
      async () => {
        await gate
        return new Response(null, { status: 204 })
      },
    )
    render(<BoardHarness onError={vi.fn()} />)

    expect(await screen.findByText(failedOneId)).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Dismiss all' }))

    await vi.waitFor(() => {
      expect(screen.queryByText(failedOneId)).not.toBeInTheDocument()
      expect(screen.queryByText(failedTwoId)).not.toBeInTheDocument()
    })
    release()
  })

  test('restores only the rejected item and rethrows the error', async () => {
    stubBoardFetch(
      [
        { id: failedOneId, status: 'failed', holderId: null },
        { id: failedTwoId, status: 'failed', holderId: null },
      ],
      async (body) =>
        body.id === failedOneId
          ? new Response(null, { status: 500 })
          : new Response(null, { status: 204 }),
    )
    const onError = vi.fn()
    render(<BoardHarness onError={onError} />)

    expect(await screen.findByText(failedOneId)).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Dismiss all' }))

    await vi.waitFor(() => {
      expect(onError).toHaveBeenCalledTimes(1)
    })
    await vi.waitFor(() => {
      expect(screen.getByText(failedOneId)).toBeInTheDocument()
    })
    expect(screen.queryByText(failedTwoId)).not.toBeInTheDocument()
  })
})
