import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { cleanup, render, screen } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { routeTree } from '../routeTree.gen'

describe('webhooks route', () => {
  withAspect(reset_page, reset_page)

  test('ready library lists webhook rules and the hook url', {
    given: {
      a_webhook_rule_in_the_library,
    },
    when: {
      the_webhooks_page_opens,
    },
    then: {
      the_rule_is_listed,
      the_hook_url_is_shown,
    },
  })

  test('failed load shows the error', {
    given: {
      the_list_fails,
    },
    when: {
      the_webhooks_page_opens,
    },
    then: {
      the_error_is_shown,
    },
  })
})

type Context = {
  listFails: boolean
}

function reset_page(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.listFails = false
}

function a_webhook_rule_in_the_library(this: Context) {
  this.listFails = false
}

function the_list_fails(this: Context) {
  this.listFails = true
}

async function the_webhooks_page_opens(this: Context) {
  const listFails = this.listFails
  vi.stubGlobal(
    'fetch',
    vi.fn(async () => {
      if (listFails) {
        return new Response('boom', { status: 500 })
      }
      return new Response(
        JSON.stringify({
          items: [
            {
              id: '11111111-1111-1111-1111-111111111111',
              event: 'push',
              owner: 'acme',
              repo: 'widgets',
              targetKind: 'workflow',
              workflowId: '22222222-2222-2222-2222-222222222222',
              data: { title: 'keep' },
              payloadField: 'payload',
            },
          ],
        }),
        { status: 200, headers: { 'content-type': 'application/json' } },
      )
    }),
  )

  const router = createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: ['/webhooks'] }),
  })
  render(<RouterProvider router={router} />)
  await router.load()
}

async function the_rule_is_listed() {
  expect(await screen.findByText('push')).toBeInTheDocument()
  expect(await screen.findByText('acme/widgets · workflow · payload')).toBeInTheDocument()
}

async function the_hook_url_is_shown() {
  expect(await screen.findByText('POST http://127.0.0.1:8087/hooks/github')).toBeInTheDocument()
}

async function the_error_is_shown() {
  expect(await screen.findByText('GitHub returned 500')).toBeInTheDocument()
}
