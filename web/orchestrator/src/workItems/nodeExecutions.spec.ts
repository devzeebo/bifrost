import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import {
  executionInputsFromIssued,
  executionOutputsFromProduced,
  fetchNodeExecutionsForRoot,
  mergeBlockedRows,
  readWorkflowSnapshotGraph,
  snapshotToDrawing,
  type NodeExecutionRow,
  type WorkflowSnapshotGraph,
} from './nodeExecutions'

describe('snapshotToDrawing', () => {
  test('preserves layout from snapshot metadata', {
    given: {
      a_fan_out_snapshot_with_one_issued_feeder,
    },
    when: {
      converting_snapshot_to_drawing,
    },
    then: {
      drawing_keeps_positions_and_styles,
    },
  })

  test('reads positions from raw workflowSnapshot metadata', {
    given: {
      raw_snapshot_metadata_with_positions,
    },
    when: {
      reading_graph_and_converting,
    },
    then: {
      drawing_keeps_positions_and_styles,
    },
  })
})

describe('mergeBlockedRows', () => {
  test('adds waiting rows for unissued nodes with inbound connections', {
    given: {
      a_fan_out_snapshot_with_one_issued_feeder,
    },
    when: {
      merging_blocked_rows,
    },
    then: {
      the_downstream_node_waits_on_the_feeder,
    },
  })
})

describe('executionInputsFromIssued', () => {
  test('maps portName to value like data.inputs', {
    given: {
      provenance_issued_inputs,
    },
    when: {
      projecting_execution_inputs,
    },
    then: {
      inputs_are_keyed_by_port_name,
    },
  })

  test('returns null for null issued inputs', {
    given: {
      null_issued_inputs,
    },
    when: {
      projecting_execution_inputs,
    },
    then: {
      projected_inputs_are_null,
    },
  })

  test('skips entries without a portName', {
    given: {
      issued_inputs_with_a_bad_entry,
    },
    when: {
      projecting_execution_inputs,
    },
    then: {
      only_valid_entries_are_projected,
    },
  })
})

describe('executionOutputsFromProduced', () => {
  test('remaps port ids to port names', {
    given: {
      produced_outputs_keyed_by_port_id,
    },
    when: {
      projecting_execution_outputs,
    },
    then: {
      outputs_are_keyed_by_port_name,
    },
  })

  test('returns null for null produced outputs', {
    given: {
      null_produced_outputs,
    },
    when: {
      projecting_execution_outputs,
    },
    then: {
      projected_outputs_are_null,
    },
  })

  test('keeps unknown keys', {
    given: {
      produced_outputs_with_an_unknown_key,
    },
    when: {
      projecting_execution_outputs,
    },
    then: {
      unknown_output_key_is_preserved,
    },
  })

  test('unwraps bare port-name map stored on the port', {
    given: {
      produced_outputs_with_nested_port_name_map,
    },
    when: {
      projecting_execution_outputs,
    },
    then: {
      nested_port_name_map_is_unwrapped,
    },
  })
})

describe('fetchNodeExecutionsForRoot', () => {
  withAspect(reset_fetch, reset_fetch)

  test('shows incomplete drafts when tracking is not ready yet', {
    given: {
      listed_child_with_ledger_but_no_tracking,
    },
    when: {
      fetching_node_executions,
    },
    then: {
      the_draft_row_is_pending,
    },
  })

  test('fails when a listed child ledger cannot load', {
    given: {
      listed_child_with_missing_ledger,
    },
    when: {
      fetching_and_catching,
    },
    then: {
      the_error_is_failed_to_load,
    },
  })

  test('fails when tracking returns a non-missing error', {
    given: {
      listed_child_with_tracking_server_error,
    },
    when: {
      fetching_and_catching,
    },
    then: {
      the_error_is_failed_to_load,
    },
  })
})

type Context = {
  snapshot: WorkflowSnapshotGraph
  issued: NodeExecutionRow[]
  rows: readonly NodeExecutionRow[]
  fetchMock: ReturnType<typeof vi.fn>
  fetched: readonly NodeExecutionRow[] | null
  error: unknown
  drawing: ReturnType<typeof snapshotToDrawing> | null
  rawMetadata: Record<string, unknown>
  issuedInputs: unknown
  projectedInputs: unknown
  producedOutputs: unknown
  outputPorts: readonly { readonly id: string; readonly name: string }[]
  projectedOutputs: unknown
}

function a_fan_out_snapshot_with_one_issued_feeder(this: Context) {
  const feederId = '11111111-1111-1111-1111-111111111111'
  const blockedId = '22222222-2222-2222-2222-222222222222'
  const feederOut = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'
  const blockedIn = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb'
  this.snapshot = {
    id: 'wf',
    name: 'fan',
    version: 1,
    nodes: [
      {
        id: 'input',
        name: 'Work item',
        style: 'work-item-input',
        position: { x: 40, y: 40 },
        inputs: [],
        outputs: [{ id: 'out', name: 'work item', schema: 'unknown' }],
        definitionSpec: null,
      },
      {
        id: feederId,
        name: 'feeder',
        style: 'harness',
        position: { x: 280, y: 40 },
        inputs: [{ id: 'in', name: 'in', schema: 'unknown' }],
        outputs: [{ id: feederOut, name: 'out', schema: 'unknown' }],
        definitionSpec: null,
      },
      {
        id: blockedId,
        name: 'blocked',
        style: 'harness',
        position: { x: 520, y: 40 },
        inputs: [{ id: blockedIn, name: 'in', schema: 'unknown' }],
        outputs: [{ id: 'bout', name: 'out', schema: 'unknown' }],
        definitionSpec: null,
      },
    ],
    connections: [
      {
        id: 'c1',
        outputPortId: 'out',
        inputPortId: 'in',
      },
      {
        id: 'c2',
        outputPortId: feederOut,
        inputPortId: blockedIn,
      },
    ],
  }
  this.issued = [
    {
      workItemId: 'work-feeder',
      nodeId: feederId,
      nodeName: 'feeder',
      face: 'needs-attention',
      status: 'needs-attention',
      issuedInputs: null,
      producedOutputs: null,
      failureReason: null,
      holderId: null,
      waitingOn: [],
    },
  ]
}

function converting_snapshot_to_drawing(this: Context) {
  this.drawing = snapshotToDrawing(this.snapshot)
}

function raw_snapshot_metadata_with_positions(this: Context) {
  this.rawMetadata = {
    workflowSnapshot: {
      id: 'wf',
      name: 'fan',
      version: 1,
      nodes: [
        {
          id: 'input',
          name: 'Work item',
          position: { x: 40, y: 40 },
          inputs: [],
          outputs: [{ id: 'out', name: 'work item', schema: 'unknown' }],
          definition: { style: 'work-item-input', spec: { inputSchema: 'unknown' } },
        },
        {
          id: '11111111-1111-1111-1111-111111111111',
          name: 'feeder',
          position: { x: 280, y: 40 },
          inputs: [{ id: 'in', name: 'in', schema: 'unknown' }],
          outputs: [
            {
              id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
              name: 'out',
              schema: 'unknown',
            },
          ],
          definition: { style: 'harness', spec: {} },
        },
      ],
      connections: [],
    },
  }
}

function reading_graph_and_converting(this: Context) {
  const graph = readWorkflowSnapshotGraph(this.rawMetadata)
  expect(graph).not.toBeNull()
  this.snapshot = graph!
  this.drawing = snapshotToDrawing(graph!)
}

function drawing_keeps_positions_and_styles(this: Context) {
  expect(this.drawing).not.toBeNull()
  const input = this.drawing!.nodes.find((node) => node.id === 'input')
  const feeder = this.drawing!.nodes.find(
    (node) => node.id === '11111111-1111-1111-1111-111111111111',
  )
  expect(input?.position).toEqual({ x: 40, y: 40 })
  expect(input?.definition?.style).toBe('work-item-input')
  expect(feeder?.position).toEqual({ x: 280, y: 40 })
  expect(feeder?.definition?.style).toBe('harness')
}

function merging_blocked_rows(this: Context) {
  this.rows = mergeBlockedRows(this.snapshot, this.issued)
}

function the_downstream_node_waits_on_the_feeder(this: Context) {
  const blocked = this.rows.find((row) => row.nodeName === 'blocked')
  expect(blocked?.face).toBe('waiting')
  expect(blocked?.workItemId).toBeNull()
  expect(blocked?.waitingOn).toHaveLength(1)
  expect(blocked?.waitingOn[0]?.feederStatus).toBe('needs-attention')
  expect(blocked?.waitingOn[0]?.feederNodeName).toBe('feeder')
}

const rootId = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'
const childId = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb'
const nodeId = 'cccccccc-cccc-cccc-cccc-cccccccccccc'

function reset_fetch(this: Context) {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  this.fetched = null
  this.error = null
  this.fetchMock = vi.fn()
  vi.stubGlobal('fetch', this.fetchMock)
}

function listed_child_with_ledger_but_no_tracking(this: Context) {
  this.fetchMock.mockImplementation(async (input: RequestInfo | URL) => {
    const url = String(input)
    if (url.includes('/list-work-items')) {
      return jsonOk({ items: [{ id: childId }] })
    }
    if (url.includes(`/get-work-item/${childId}`)) {
      return jsonOk({
        id: childId,
        status: 'pending',
        metadata: {
          nodeId,
          nodeName: 'draft-node',
        },
      })
    }
    if (url.includes(`/get-tracked-work-item/${childId}`)) {
      return new Response(null, { status: 404 })
    }
    if (url.includes(`/get-work-item/${rootId}`)) {
      return jsonOk({
        id: rootId,
        status: 'executing',
        metadata: {},
      })
    }
    throw new Error(`unexpected fetch ${url}`)
  })
}

function listed_child_with_missing_ledger(this: Context) {
  this.fetchMock.mockImplementation(async (input: RequestInfo | URL) => {
    const url = String(input)
    if (url.includes('/list-work-items')) {
      return jsonOk({ items: [{ id: childId }] })
    }
    if (url.includes(`/get-work-item/${childId}`)) {
      return new Response(null, { status: 404 })
    }
    throw new Error(`unexpected fetch ${url}`)
  })
}

function listed_child_with_tracking_server_error(this: Context) {
  this.fetchMock.mockImplementation(async (input: RequestInfo | URL) => {
    const url = String(input)
    if (url.includes('/list-work-items')) {
      return jsonOk({ items: [{ id: childId }] })
    }
    if (url.includes(`/get-work-item/${childId}`)) {
      return jsonOk({
        id: childId,
        status: 'pending',
        metadata: {
          nodeId,
          nodeName: 'draft-node',
        },
      })
    }
    if (url.includes(`/get-tracked-work-item/${childId}`)) {
      return new Response(null, { status: 500 })
    }
    throw new Error(`unexpected fetch ${url}`)
  })
}

async function fetching_node_executions(this: Context) {
  this.fetched = await fetchNodeExecutionsForRoot(rootId)
}

async function fetching_and_catching(this: Context) {
  try {
    this.fetched = await fetchNodeExecutionsForRoot(rootId)
  } catch (error) {
    this.error = error
  }
}

function the_draft_row_is_pending(this: Context) {
  expect(this.error).toBeNull()
  expect(this.fetched).toHaveLength(1)
  expect(this.fetched?.[0]).toMatchObject({
    workItemId: childId,
    nodeId,
    nodeName: 'draft-node',
    face: 'pending',
    status: 'pending',
    holderId: null,
  })
}

function the_error_is_failed_to_load(this: Context) {
  expect(this.error).toBeInstanceOf(Error)
  expect((this.error as Error).message).toBe('Failed to load node executions')
}

function provenance_issued_inputs(this: Context) {
  this.issuedInputs = {
    '4255e533-ae40-4c94-94fc-1497899c60f4': {
      from: {
        nodeId: 'c37a381a-8ccb-4c2c-bd50-ecd77ec583b0',
        nodeName: 'Work item',
        outputPortId: 'c170aa87-2226-463a-bdd6-fe35dc4b0b4c',
        outputPortName: 'work item',
      },
      value: { letsdoit: 'again' },
      portId: '4255e533-ae40-4c94-94fc-1497899c60f4',
      portName: 'in',
    },
  }
}

function null_issued_inputs(this: Context) {
  this.issuedInputs = null
}

function issued_inputs_with_a_bad_entry(this: Context) {
  this.issuedInputs = {
    good: {
      portName: 'in',
      value: { ok: true },
    },
    bad: {
      value: 'missing-name',
    },
    alsoBad: 'not-an-object',
  }
}

function projecting_execution_inputs(this: Context) {
  this.projectedInputs = executionInputsFromIssued(this.issuedInputs)
}

function inputs_are_keyed_by_port_name(this: Context) {
  expect(this.projectedInputs).toEqual({
    in: { letsdoit: 'again' },
  })
}

function projected_inputs_are_null(this: Context) {
  expect(this.projectedInputs).toBeNull()
}

function only_valid_entries_are_projected(this: Context) {
  expect(this.projectedInputs).toEqual({
    in: { ok: true },
  })
}

function produced_outputs_keyed_by_port_id(this: Context) {
  this.producedOutputs = {
    '5cfe5aa9-895d-4447-9eb6-35b008bf5cb4': { letsdoit: 'again' },
  }
  this.outputPorts = [
    { id: '5cfe5aa9-895d-4447-9eb6-35b008bf5cb4', name: 'out' },
  ]
}

function null_produced_outputs(this: Context) {
  this.producedOutputs = null
  this.outputPorts = [{ id: 'out-id', name: 'out' }]
}

function produced_outputs_with_an_unknown_key(this: Context) {
  this.producedOutputs = {
    'known-id': 1,
    'mystery-id': 2,
  }
  this.outputPorts = [{ id: 'known-id', name: 'out' }]
}

function projecting_execution_outputs(this: Context) {
  this.projectedOutputs = executionOutputsFromProduced(this.producedOutputs, this.outputPorts)
}

function outputs_are_keyed_by_port_name(this: Context) {
  expect(this.projectedOutputs).toEqual({
    out: { letsdoit: 'again' },
  })
}

function projected_outputs_are_null(this: Context) {
  expect(this.projectedOutputs).toBeNull()
}

function unknown_output_key_is_preserved(this: Context) {
  expect(this.projectedOutputs).toEqual({
    out: 1,
    'mystery-id': 2,
  })
}

function produced_outputs_with_nested_port_name_map(this: Context) {
  this.producedOutputs = {
    '5cfe5aa9-895d-4447-9eb6-35b008bf5cb4': {
      out: { 'a value': 'has a value' },
    },
  }
  this.outputPorts = [
    { id: '5cfe5aa9-895d-4447-9eb6-35b008bf5cb4', name: 'out' },
  ]
}

function nested_port_name_map_is_unwrapped(this: Context) {
  expect(this.projectedOutputs).toEqual({
    out: { 'a value': 'has a value' },
  })
}

function jsonOk(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  })
}
