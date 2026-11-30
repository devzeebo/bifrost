import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import type { WorkItemRun } from '../../workItems/types'
import { RunList } from './RunList'

const runId = '22222222-2222-2222-2222-222222222222'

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
})

type Context = {
  runs: readonly WorkItemRun[]
  inputs: unknown
  outputs: unknown
}

function reset(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.runs = []
  this.inputs = null
  this.outputs = null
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
