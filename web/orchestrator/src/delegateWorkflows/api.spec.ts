import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { WorkflowNotFoundError } from '../workflows/api'
import { createAttachedDelegateWorkItem, delegateWorkflowApi } from './api'
import { createExecuteWorkflowNode, emptyDelegateDrawing } from './drawing'

describe('delegate workflow api', () => {
  withAspect(reset_fetch, reset_fetch)

  test('list queries the delegate workflow library', {
    given: {
      an_empty_list_response,
    },
    when: {
      listing_delegate_workflows,
    },
    then: {
      list_was_queried,
    },
  })

  test('get requests a specific delegate workflow ref', {
    given: {
      a_not_found_response,
    },
    when: {
      getting_the_head_ref_fails,
    },
    then: {
      head_ref_was_queried,
      a_not_found_error_is_thrown,
    },
  })

  test('save posts the drawing with execute-workflow specs', {
    given: {
      an_empty_success_response,
    },
    when: {
      saving_a_delegate_workflow,
    },
    then: {
      save_was_posted_with_the_execute_spec,
    },
  })

  test('publish posts the delegate workflow version', {
    given: {
      an_empty_success_response,
    },
    when: {
      publishing_a_version,
    },
    then: {
      publish_was_posted,
    },
  })

  test('createAttachedDelegateWorkItem posts data and workspace', {
    given: {
      an_empty_success_response,
    },
    when: {
      creating_a_delegate_work_item,
    },
    then: {
      delegate_work_item_was_posted,
    },
  })

  test('createAttachedDelegateWorkItem omits an empty workspace', {
    given: {
      an_empty_success_response,
    },
    when: {
      creating_a_delegate_work_item_without_workspace,
    },
    then: {
      workspace_was_omitted,
    },
  })
})

type Context = {
  fetchMock: ReturnType<typeof vi.fn>
  error: unknown
}

function reset_fetch(this: Context) {
  this.fetchMock = vi.fn()
  this.error = undefined
  vi.stubGlobal('fetch', this.fetchMock)
}

function an_empty_list_response(this: Context) {
  this.fetchMock.mockResolvedValue(
    new Response(JSON.stringify({ items: [] }), {
      status: 200,
      headers: { 'content-type': 'application/json' },
    }),
  )
}

function a_not_found_response(this: Context) {
  this.fetchMock.mockResolvedValue(
    new Response(JSON.stringify({ detail: 'missing' }), {
      status: 404,
      headers: { 'content-type': 'application/json' },
    }),
  )
}

function an_empty_success_response(this: Context) {
  this.fetchMock.mockResolvedValue(new Response(null, { status: 204 }))
}

async function listing_delegate_workflows(this: Context) {
  await delegateWorkflowApi.list()
}

async function getting_the_head_ref_fails(this: Context) {
  try {
    await delegateWorkflowApi.get('11111111-1111-1111-1111-111111111111', 'head')
  } catch (error) {
    this.error = error
  }
}

async function saving_a_delegate_workflow(this: Context) {
  const base = emptyDelegateDrawing('11111111-1111-1111-1111-111111111111', 'Review loop')
  const execute = createExecuteWorkflowNode({ id: 'exec-1', x: 0, y: 0 })
  await delegateWorkflowApi.save({
    drawing: {
      ...base,
      nodes: [
        ...base.nodes,
        {
          ...execute,
          definition: {
            style: 'execute-workflow',
            spec: { workflowId: 'wf-1', outputTransformer: 'export function handler() {}' },
          },
        },
      ],
    },
    expectedVersion: 2,
  })
}

async function publishing_a_version(this: Context) {
  await delegateWorkflowApi.publish('11111111-1111-1111-1111-111111111111', 'version-1')
}

async function creating_a_delegate_work_item(this: Context) {
  await createAttachedDelegateWorkItem({
    workItemId: 'wi-1',
    delegateWorkflowId: 'dw-1',
    data: { pr: 1 },
    workspace: 'repo',
  })
}

async function creating_a_delegate_work_item_without_workspace(this: Context) {
  await createAttachedDelegateWorkItem({
    workItemId: 'wi-1',
    delegateWorkflowId: 'dw-1',
    data: { pr: 1 },
    workspace: '',
  })
}

function list_was_queried(this: Context) {
  expect(this.fetchMock).toHaveBeenCalledWith(
    '/list-delegate-workflows',
    expect.objectContaining({ method: 'QUERY' }),
  )
}

function head_ref_was_queried(this: Context) {
  expect(this.fetchMock).toHaveBeenCalledWith(
    '/get-delegate-workflow/11111111-1111-1111-1111-111111111111/head',
    expect.objectContaining({ method: 'QUERY' }),
  )
}

function a_not_found_error_is_thrown(this: Context) {
  expect(this.error).toBeInstanceOf(WorkflowNotFoundError)
}

function save_was_posted_with_the_execute_spec(this: Context) {
  const [path, init] = this.fetchMock.mock.calls[0] as [string, RequestInit]
  expect(path).toBe('/save-delegate-workflow')
  const body = JSON.parse(init.body as string) as {
    expectedVersion: number
    overwrite: boolean
    nodes: { id: string; definition: unknown }[]
  }
  expect(body.expectedVersion).toBe(2)
  expect(body.overwrite).toBe(false)
  expect(body.nodes.find((node) => node.id === 'exec-1')?.definition).toEqual({
    style: 'execute-workflow',
    spec: { workflowId: 'wf-1', outputTransformer: 'export function handler() {}' },
  })
}

function publish_was_posted(this: Context) {
  expect(this.fetchMock).toHaveBeenCalledWith(
    '/publish-delegate-workflow-version',
    expect.objectContaining({
      method: 'POST',
      body: JSON.stringify({ id: '11111111-1111-1111-1111-111111111111', versionId: 'version-1' }),
    }),
  )
}

function delegate_work_item_was_posted(this: Context) {
  const [path, init] = this.fetchMock.mock.calls[0] as [string, RequestInit]
  expect(path).toBe('/create-attached-delegate-work-item')
  expect(JSON.parse(init.body as string)).toEqual({
    workItemId: 'wi-1',
    delegateWorkflowId: 'dw-1',
    data: { pr: 1 },
    workspace: 'repo',
    status: 'pending',
    actor: 'orchestrator-ui',
    reason: 'submitted from status',
  })
}

function workspace_was_omitted(this: Context) {
  const [, init] = this.fetchMock.mock.calls[0] as [string, RequestInit]
  expect(JSON.parse(init.body as string)).not.toHaveProperty('workspace')
}
