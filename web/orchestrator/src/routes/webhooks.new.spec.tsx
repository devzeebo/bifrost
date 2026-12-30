import { createMemoryHistory, createRouter, RouterProvider } from '@tanstack/react-router'
import { cleanup, render, screen } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { routeTree } from '../routeTree.gen'

const workflowId = '22222222-2222-2222-2222-222222222222'

describe('new webhook rule route', () => {
  withAspect(reset_page, reset_page)

  test('the form shows event, workflow, and payload field inputs', {
    given: {
      a_published_workflow,
    },
    when: {
      the_new_rule_page_opens,
    },
    then: {
      the_event_field_is_shown,
      the_workflow_picker_is_shown,
      the_payload_field_is_shown,
      the_actions_field_is_shown,
    },
  })
})

type Context = {
  ready: boolean
}

function reset_page(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.ready = false
}

function a_published_workflow(this: Context) {
  this.ready = true
}

async function the_new_rule_page_opens(this: Context) {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const path = String(input)
      if (path.includes('/list-workflows')) {
        return json({
          items: [
            {
              id: workflowId,
              name: 'Ingest push',
              publishedVersion: 1,
              headVersion: 1,
              hasUnpublishedChanges: false,
              source: { repository: 'local', repositoryId: null, subpath: 'wf', ref: 'main' },
            },
          ],
        })
      }
      if (path.includes('/list-delegate-workflows')) {
        return json({ items: [] })
      }
      if (path.includes('/get-workflow/')) {
        return json({
          id: workflowId,
          name: 'Ingest push',
          version: 1,
          commitSha: null,
          isPublished: true,
          source: { repository: 'local', repositoryId: null, subpath: 'wf', ref: 'main' },
          nodes: [
            {
              id: '33333333-3333-3333-3333-333333333333',
              name: 'Work item',
              position: { x: 0, y: 0 },
              inputs: [],
              outputs: [{ id: '44444444-4444-4444-4444-444444444444', name: 'work item', schema: 'object' }],
              definition: { style: 'work-item-input', spec: { inputSchema: '{title:string;payload:unknown}' } },
            },
          ],
          connections: [],
        })
      }
      return new Response('not found', { status: 404 })
    }),
  )

  const router = createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: ['/webhooks/new'] }),
  })
  render(<RouterProvider router={router} />)
  await router.load()
}

async function the_event_field_is_shown() {
  expect(await screen.findByText('Event')).toBeInTheDocument()
}

async function the_workflow_picker_is_shown() {
  expect(await screen.findByText('Ingest push (22222222)')).toBeInTheDocument()
}

async function the_payload_field_is_shown() {
  expect(await screen.findByDisplayValue('payload')).toBeInTheDocument()
}

async function the_actions_field_is_shown() {
  expect(await screen.findByText('Actions')).toBeInTheDocument()
}

const json = (body: unknown) =>
  new Response(JSON.stringify(body), { status: 200, headers: { 'content-type': 'application/json' } })
