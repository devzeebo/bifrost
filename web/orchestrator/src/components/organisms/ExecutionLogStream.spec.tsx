import { act, cleanup, render, waitFor } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import type { NodeExecutionRow } from '../../workItems/nodeExecutions'
import type { WorkItemRun } from '../../workItems/types'
import type { WorkflowNode } from '../../workflows/types'
import { ExecutionLogStream } from './ExecutionLogStream'

const scriptNodeId = '11111111-1111-1111-1111-111111111111'
const harnessNodeId = '33333333-3333-3333-3333-333333333333'
const scriptWorkItemId = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb'
const harnessWorkItemId = 'cccccccc-cccc-cccc-cccc-cccccccccccc'
const scriptRunId = '22222222-2222-2222-2222-222222222222'
const harnessRunId = '44444444-4444-4444-4444-444444444444'
const earlierRunId = '55555555-5555-5555-5555-555555555555'

describe('ExecutionLogStream', () => {
  withAspect(reset, reset)

  test('a succeeded node loads its logs from the ended run', {
    given: {
      a_succeeded_script_node,
      the_script_run_has_ended_with_output,
    },
    when: {
      the_stream_renders,
    },
    then: {
      the_script_group_shows_the_ended_output,
      no_socket_was_opened,
    },
  })

  test('a running node streams chunk frames into its group', {
    given: {
      a_running_script_node,
      the_script_run_is_open,
    },
    when: {
      the_stream_renders,
      the_socket_sends_stdout_chunks,
    },
    then: {
      the_script_group_shows_the_streamed_output,
    },
  })

  test('a retried node lists every run with only the latest expanded', {
    given: {
      a_succeeded_script_node,
      the_script_node_was_retried,
    },
    when: {
      the_stream_renders,
    },
    then: {
      both_runs_are_listed_with_only_the_latest_expanded,
    },
  })

  test('issued nodes render expanded groups in execution order', {
    given: {
      a_succeeded_script_node,
      a_succeeded_harness_node_after_it,
      the_script_run_has_ended_with_output,
    },
    when: {
      the_stream_renders,
    },
    then: {
      both_groups_are_expanded_in_execution_order,
    },
  })
})

type Context = {
  nodes: WorkflowNode[]
  nodeExecutions: NodeExecutionRow[]
  runsByWorkItem: Record<string, readonly WorkItemRun[]>
  stdoutByRun: Record<string, string>
  fetchMock: ReturnType<typeof vi.fn>
}

class FakeWebSocket {
  static instances: FakeWebSocket[] = []
  readonly url: string
  private readonly listeners = new Map<string, ((event: unknown) => void)[]>()

  constructor(url: string) {
    this.url = url
    FakeWebSocket.instances.push(this)
  }

  addEventListener(type: string, listener: (event: unknown) => void) {
    this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener])
  }

  close() {}

  emit(type: string, event: unknown) {
    for (const listener of this.listeners.get(type) ?? []) {
      listener(event)
    }
  }
}

function reset(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  FakeWebSocket.instances = []
  this.nodes = []
  this.nodeExecutions = []
  this.runsByWorkItem = {}
  this.stdoutByRun = {}
  this.fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
    if (url.includes('/list-runs-for-work-item')) {
      const body = JSON.parse(String(init?.body ?? '{}')) as { workItemId?: string }
      return jsonOk({ items: this.runsByWorkItem[body.workItemId ?? ''] ?? [] })
    }
    const runMatch = /\/get-run\/([^/]+)/.exec(url)
    if (runMatch) {
      const runId = runMatch[1]!
      return jsonOk({
        id: runId,
        workItemId: scriptWorkItemId,
        position: 1,
        createdAt: '2026-11-09T12:00:00Z',
        outcome: 'succeeded',
        outcomeReason: null,
        data: {
          execution: {
            style: 'script',
            exitCode: 0,
            stdout: this.stdoutByRun[runId] ?? '',
            stderr: '',
            transcriptTruncated: false,
          },
        },
        metadata: {},
      })
    }
    throw new Error(`unexpected fetch ${url}`)
  })
  vi.stubGlobal('fetch', this.fetchMock)
  vi.stubGlobal('WebSocket', FakeWebSocket)
}

function a_succeeded_script_node(this: Context) {
  this.nodes.push(nodeFor(scriptNodeId, 'script-node', 'script'))
  this.nodeExecutions.push(rowFor(scriptWorkItemId, scriptNodeId, 'script-node', 'succeeded'))
}

function a_running_script_node(this: Context) {
  this.nodes.push(nodeFor(scriptNodeId, 'script-node', 'script'))
  this.nodeExecutions.push(rowFor(scriptWorkItemId, scriptNodeId, 'script-node', 'running'))
}

function a_succeeded_harness_node_after_it(this: Context) {
  this.nodes.push(nodeFor(harnessNodeId, 'harness-node', 'harness'))
  this.nodeExecutions.push(rowFor(harnessWorkItemId, harnessNodeId, 'harness-node', 'succeeded'))
  this.runsByWorkItem[harnessWorkItemId] = [runFor(harnessRunId, harnessWorkItemId, 'succeeded')]
}

function the_script_run_has_ended_with_output(this: Context) {
  this.runsByWorkItem[scriptWorkItemId] = [runFor(scriptRunId, scriptWorkItemId, 'succeeded')]
  this.stdoutByRun[scriptRunId] = 'ended script output'
}

function the_script_node_was_retried(this: Context) {
  this.runsByWorkItem[scriptWorkItemId] = [
    runFor(earlierRunId, scriptWorkItemId, 'failed'),
    { ...runFor(scriptRunId, scriptWorkItemId, 'succeeded'), position: 2 },
  ]
  this.stdoutByRun[earlierRunId] = 'earlier run output'
  this.stdoutByRun[scriptRunId] = 'latest run output'
}

function the_script_run_is_open(this: Context) {
  this.runsByWorkItem[scriptWorkItemId] = [runFor(scriptRunId, scriptWorkItemId, null)]
}

function the_stream_renders(this: Context) {
  render(
    <ExecutionLogStream
      nodeExecutions={this.nodeExecutions}
      nodes={this.nodes}
      focusedNodeId={null}
      focusRequest={0}
    />,
  )
}

async function the_socket_sends_stdout_chunks() {
  await waitFor(() => {
    expect(FakeWebSocket.instances.length).toBe(1)
  })
  const socket = FakeWebSocket.instances[0]!
  expect(socket.url).toContain(`/runs/${scriptRunId}/execution-log`)
  act(() => {
    socket.emit('message', { data: chunkFrame(1, 'line one\n') })
    socket.emit('message', { data: chunkFrame(2, 'line two\n') })
  })
}

async function the_script_group_shows_the_ended_output() {
  await waitFor(() => {
    expect(groupText(scriptNodeId)).toContain('ended script output')
  })
  expect(groupText(scriptNodeId)).toContain('ended')
}

async function both_runs_are_listed_with_only_the_latest_expanded() {
  await waitFor(() => {
    expect(groupText(scriptNodeId)).toContain('latest run output')
  })
  const runs = [...document.querySelectorAll('[data-log-run]')]
  expect(runs.map((run) => run.getAttribute('data-log-run'))).toEqual([earlierRunId, scriptRunId])
  expect(runs[0]!.querySelector('button')?.getAttribute('aria-expanded')).toBe('false')
  expect(runs[1]!.querySelector('button')?.getAttribute('aria-expanded')).toBe('true')
  expect(groupText(scriptNodeId)).not.toContain('earlier run output')
}

function no_socket_was_opened() {
  expect(FakeWebSocket.instances).toEqual([])
}

async function the_script_group_shows_the_streamed_output() {
  await waitFor(() => {
    expect(groupText(scriptNodeId)).toContain('line one')
  })
  expect(groupText(scriptNodeId)).toContain('line two')
  expect(groupText(scriptNodeId)).toContain('live')
}

function both_groups_are_expanded_in_execution_order() {
  const groups = [...document.querySelectorAll('[data-log-group]')]
  expect(groups.map((group) => group.getAttribute('data-log-group'))).toEqual([
    scriptNodeId,
    harnessNodeId,
  ])
  for (const group of groups) {
    expect(group.querySelector('button')?.getAttribute('aria-expanded')).toBe('true')
  }
}

function groupText(nodeId: string): string {
  return document.querySelector(`[data-log-group="${nodeId}"]`)?.textContent ?? ''
}

function nodeFor(id: string, name: string, style: 'harness' | 'script'): WorkflowNode {
  return {
    id,
    name,
    position: { x: 0, y: 0 },
    inputs: [],
    outputs: [],
    definition: { style, spec: null },
  } as unknown as WorkflowNode
}

function rowFor(
  workItemId: string,
  nodeId: string,
  nodeName: string,
  face: NodeExecutionRow['face'],
): NodeExecutionRow {
  return {
    workItemId,
    nodeId,
    nodeName,
    face,
    status: face === 'waiting' ? 'waiting' : (face as NodeExecutionRow['status']),
    issuedInputs: null,
    producedOutputs: null,
    failureReason: null,
    holderId: null,
    waitingOn: [],
  }
}

function runFor(id: string, workItemId: string, outcome: WorkItemRun['outcome']): WorkItemRun {
  return {
    id,
    workItemId,
    position: 1,
    createdAt: '2026-11-09T12:00:00Z',
    outcome,
    outcomeReason: null,
  }
}

function chunkFrame(sequence: number, text: string): string {
  return JSON.stringify({
    type: 'chunk',
    chunk: {
      runId: scriptRunId,
      workItemId: scriptWorkItemId,
      workerId: 'worker',
      stream: 'stdout',
      sequence,
      text,
    },
  })
}

function jsonOk(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
}
