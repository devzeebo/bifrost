import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import type { WorkItemRun } from '../../workItems/types'
import { RunList } from './RunList'

const runId = '22222222-2222-2222-2222-222222222222'
const latestRunId = '33333333-3333-3333-3333-333333333333'

describe('RunList', () => {
  withAspect(reset, reset)

  test('expands a run into inputs, logs, and outputs panels', {
    given: {
      a_failed_run_with_stdout_and_io,
    },
    when: {
      the_list_renders,
      show_details_is_clicked,
    },
    then: {
      the_three_panels_are_visible,
      stdout_is_visible,
      inputs_and_outputs_are_visible,
      the_outcome_reason_is_visible,
    },
  })

  test('auto-expands only the latest run when autoExpandLatest is enabled', {
    given: {
      two_runs_with_details,
    },
    when: {
      the_list_renders_with_auto_expand_latest,
    },
    then: {
      only_the_latest_run_is_expanded,
    },
  })
})

type Context = {
  runs: readonly WorkItemRun[]
  inputs: unknown
  outputs: unknown
  fetchedRunIds: string[]
}

function reset(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.runs = []
  this.inputs = null
  this.outputs = null
  this.fetchedRunIds = []
}

function a_failed_run_with_stdout_and_io(this: Context) {
  this.runs = [
    {
      id: runId,
      workItemId: '11111111-1111-1111-1111-111111111111',
      position: 1,
      createdAt: '2026-11-09T12:00:00Z',
      outcome: 'failed',
      outcomeReason: 'script exited 1',
    },
  ]
  this.inputs = {
    in: {
      portId: 'in',
      portName: 'in',
      value: { prompt: 'hello' },
    },
  }
  this.outputs = {
    nout: { result: 42 },
  }
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input)
      if (url.includes(`/get-run/${runId}`)) {
        return new Response(
          JSON.stringify({
            id: runId,
            workItemId: '11111111-1111-1111-1111-111111111111',
            position: 1,
            createdAt: '2026-11-09T12:00:00Z',
            outcome: 'failed',
            outcomeReason: 'script exited 1',
            data: {
              execution: {
                style: 'script',
                exitCode: 1,
                stdout: 'hello from script',
                stderr: '',
                transcriptTruncated: false,
              },
            },
            metadata: {},
          }),
          {
            status: 200,
            headers: { 'content-type': 'application/json' },
          },
        )
      }
      throw new Error(`unexpected fetch ${url}`)
    }),
  )
}

function the_list_renders(this: Context) {
  render(<RunList runs={this.runs} inputs={this.inputs} outputs={this.outputs} />)
}

async function show_details_is_clicked() {
  fireEvent.click(await screen.findByRole('button', { name: 'Show details' }))
}

async function the_three_panels_are_visible() {
  expect(await screen.findByText('Inputs')).toBeInTheDocument()
  expect(screen.getByText('Logs')).toBeInTheDocument()
  expect(screen.getByText('Outputs')).toBeInTheDocument()
}

async function stdout_is_visible() {
  expect(await screen.findByText('hello from script')).toBeInTheDocument()
  expect(screen.getByText('Stdout')).toBeInTheDocument()
}

function inputs_and_outputs_are_visible() {
  expect(screen.getByText(/"prompt": "hello"/)).toBeInTheDocument()
  expect(screen.getByText(/"result": 42/)).toBeInTheDocument()
}

function the_outcome_reason_is_visible() {
  expect(screen.getByText('script exited 1')).toBeInTheDocument()
}

function two_runs_with_details(this: Context) {
  this.runs = [
    {
      id: runId,
      workItemId: '11111111-1111-1111-1111-111111111111',
      position: 1,
      createdAt: '2026-11-09T12:00:00Z',
      outcome: 'failed',
      outcomeReason: 'first attempt failed',
    },
    {
      id: latestRunId,
      workItemId: '11111111-1111-1111-1111-111111111111',
      position: 2,
      createdAt: '2026-11-09T12:05:00Z',
      outcome: 'succeeded',
      outcomeReason: null,
    },
  ]
  const fetchedRunIds = this.fetchedRunIds
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input)
      if (url.includes(`/get-run/${runId}`)) {
        fetchedRunIds.push(runId)
        return new Response(
          JSON.stringify({
            id: runId,
            workItemId: '11111111-1111-1111-1111-111111111111',
            position: 1,
            createdAt: '2026-11-09T12:00:00Z',
            outcome: 'failed',
            outcomeReason: 'first attempt failed',
            data: {
              execution: {
                style: 'script',
                exitCode: 1,
                stdout: 'first run output',
                stderr: '',
                transcriptTruncated: false,
              },
            },
            metadata: {},
          }),
          { status: 200, headers: { 'content-type': 'application/json' } },
        )
      }
      if (url.includes(`/get-run/${latestRunId}`)) {
        fetchedRunIds.push(latestRunId)
        return new Response(
          JSON.stringify({
            id: latestRunId,
            workItemId: '11111111-1111-1111-1111-111111111111',
            position: 2,
            createdAt: '2026-11-09T12:05:00Z',
            outcome: 'succeeded',
            outcomeReason: null,
            data: {
              execution: {
                style: 'script',
                exitCode: 0,
                stdout: 'latest run output',
                stderr: '',
                transcriptTruncated: false,
              },
            },
            metadata: {},
          }),
          { status: 200, headers: { 'content-type': 'application/json' } },
        )
      }
      throw new Error(`unexpected fetch ${url}`)
    }),
  )
}

function the_list_renders_with_auto_expand_latest(this: Context) {
  render(
    <RunList
      runs={this.runs}
      inputs={this.inputs}
      outputs={this.outputs}
      autoExpandLatest
    />,
  )
}

async function only_the_latest_run_is_expanded(this: Context) {
  expect(await screen.findByText('latest run output')).toBeInTheDocument()
  expect(screen.queryByText('first run output')).not.toBeInTheDocument()
  expect(screen.getAllByRole('button', { name: 'Hide details' })).toHaveLength(1)
  expect(screen.getAllByRole('button', { name: 'Show details' })).toHaveLength(1)
  expect(this.fetchedRunIds).toEqual([latestRunId])
}
