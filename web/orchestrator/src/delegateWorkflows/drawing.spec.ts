import { normalizeTypeScript } from '@orchestraion/type-schema'
import { describe, expect } from 'vitest'
import test from 'vitest-gwt'
import { emptyDrawing, isWorkflowOutputNode } from '../workflows/drawing'
import type { WorkflowDrawing, WorkflowNode } from '../workflows/types'
import {
  buildDelegateGateSpec,
  buildExecuteWorkflowSpec,
  connectedInputUnion,
  createDelegateGateNode,
  createDelegateWorkItemInputNode,
  createExecuteWorkflowNode,
  delegateDrawingOperations,
  emptyDelegateDrawing,
  readDelegateGateSpec,
  readExecuteWorkflowSpec,
  readSubWorkflowShape,
  type SubWorkflowShape,
} from './drawing'

describe('delegate workflow drawing', () => {
  test('emptyDelegateDrawing seeds work item input and output nodes', {
    when: {
      creating_an_empty_delegate_drawing,
    },
    then: {
      drawing_has_input_and_output_nodes,
    },
  })

  test('connecting an execute node input adds a spare input port', {
    given: {
      a_delegate_drawing_with_an_execute_node,
    },
    when: {
      connecting_the_entry_to_the_execute_node,
    },
    then: {
      execute_node_has_a_spare_input,
      connected_input_inherits_the_work_item_type,
    },
  })

  test('an execute node can loop back to its own spare input', {
    given: {
      a_delegate_drawing_with_an_execute_node,
      the_entry_is_connected_to_the_execute_node,
    },
    when: {
      connecting_the_execute_output_back_to_its_spare_input,
    },
    then: {
      the_self_loop_is_connected,
      execute_node_has_a_new_spare_input_after_the_loop,
    },
  })

  test('two execute nodes can form a cycle', {
    given: {
      a_delegate_drawing_with_two_execute_nodes_in_sequence,
    },
    when: {
      connecting_the_second_back_to_the_first,
    },
    then: {
      the_cycle_is_connected,
      first_node_has_a_spare_input,
    },
  })

  test('removing an input port drops its transformer', {
    given: {
      a_delegate_drawing_with_an_execute_node,
      the_entry_is_connected_to_the_execute_node,
      the_connected_port_has_a_transformer,
    },
    when: {
      removing_the_connected_port,
    },
    then: {
      the_transformer_is_gone,
      execute_node_still_has_a_spare_input,
    },
  })

  test('static nodes cannot be removed', {
    given: {
      a_delegate_drawing_with_an_execute_node,
    },
    when: {
      removing_the_entry_and_output,
    },
    then: {
      static_nodes_remain,
    },
  })

  test('connectedInputUnion joins distinct connected input types', {
    given: {
      an_execute_node_with_two_typed_connected_inputs,
    },
    when: {
      reading_the_connected_input_union,
    },
    then: {
      union_is_parenthesized,
    },
  })

  test('buildExecuteWorkflowSpec omits empty fields', {
    when: {
      building_an_empty_execute_spec,
    },
    then: {
      execute_spec_is_empty,
    },
  })

  test('execute spec round-trips through read and build', {
    when: {
      round_tripping_a_full_execute_spec,
    },
    then: {
      execute_spec_is_unchanged,
    },
  })

  test('a gate output inherits its input type and passes it downstream', {
    given: {
      a_delegate_drawing_with_two_gates_in_sequence,
    },
    when: {
      connecting_the_entry_to_the_first_gate,
    },
    then: {
      both_gates_output_the_work_item_type,
      the_first_gate_has_a_spare_input,
    },
  })

  test('removing a gate input port drops its connection', {
    given: {
      a_delegate_drawing_with_two_gates_in_sequence,
      the_entry_is_connected_to_the_first_gate,
    },
    when: {
      removing_the_first_gates_connected_port,
    },
    then: {
      the_first_gate_is_disconnected_and_unknown,
    },
  })

  test('gate spec round-trips and omits an empty description', {
    when: {
      round_tripping_gate_specs,
    },
    then: {
      gate_specs_round_trip,
    },
  })

  test('readSubWorkflowShape reads the entry input type and inherited output type', {
    given: {
      a_workflow_with_typed_entry_and_output,
    },
    when: {
      reading_the_sub_workflow_shape,
    },
    then: {
      shape_has_input_and_output_types,
    },
  })
})

type Context = {
  drawing: WorkflowDrawing
  entry: WorkflowNode
  first: WorkflowNode
  second: WorkflowNode
  workflow: WorkflowDrawing
  shape: SubWorkflowShape
  union: string
  spec: Record<string, unknown>
  roundTripped: Record<string, unknown>
  transformerPortId: string
  gateSpecs: readonly Record<string, unknown>[]
}

const OPS = delegateDrawingOperations

function creating_an_empty_delegate_drawing(this: Context) {
  this.drawing = emptyDelegateDrawing('11111111-1111-1111-1111-111111111111')
}

function drawing_has_input_and_output_nodes(this: Context) {
  expect(this.drawing.nodes.map((node) => node.definition?.style)).toEqual([
    'work-item-input',
    'output',
  ])
  expect(this.drawing.nodes[0]?.outputs[0]?.schema).toBe('{ data: unknown; workspace?: string }')
}

function a_delegate_drawing_with_an_execute_node(this: Context) {
  const base = emptyDelegateDrawing('11111111-1111-1111-1111-111111111111')
  this.entry = base.nodes[0]!
  this.first = createExecuteWorkflowNode({ id: 'exec-1', x: 300, y: 40 })
  this.drawing = { ...base, nodes: [...base.nodes, this.first] }
}

function a_delegate_drawing_with_two_execute_nodes_in_sequence(this: Context) {
  a_delegate_drawing_with_an_execute_node.call(this)
  this.second = createExecuteWorkflowNode({ id: 'exec-2', x: 500, y: 40 })
  this.drawing = { ...this.drawing, nodes: [...this.drawing.nodes, this.second] }
  the_entry_is_connected_to_the_execute_node.call(this)
  this.drawing = OPS.addConnection(
    this.drawing,
    nodeById(this.drawing, 'exec-1').outputs[0]!.id,
    nodeById(this.drawing, 'exec-2').inputs[0]!.id,
  )
}

function a_delegate_drawing_with_two_gates_in_sequence(this: Context) {
  const base = emptyDelegateDrawing('11111111-1111-1111-1111-111111111111')
  this.entry = base.nodes[0]!
  this.first = createDelegateGateNode({ id: 'gate-1', x: 300, y: 40 })
  this.second = createDelegateGateNode({ id: 'gate-2', x: 500, y: 40 })
  this.drawing = OPS.addConnection(
    { ...base, nodes: [...base.nodes, this.second, this.first] },
    this.first.outputs[0]!.id,
    this.second.inputs[0]!.id,
  )
}

function connecting_the_entry_to_the_first_gate(this: Context) {
  this.drawing = OPS.addConnection(
    this.drawing,
    this.entry.outputs[0]!.id,
    nodeById(this.drawing, 'gate-1').inputs[0]!.id,
  )
}

function the_entry_is_connected_to_the_first_gate(this: Context) {
  connecting_the_entry_to_the_first_gate.call(this)
}

function removing_the_first_gates_connected_port(this: Context) {
  this.drawing = OPS.removePort(this.drawing, 'gate-1', nodeById(this.drawing, 'gate-1').inputs[0]!.id)
}

function round_tripping_gate_specs(this: Context) {
  this.gateSpecs = [
    buildDelegateGateSpec(readDelegateGateSpec({ body: 'export default () => ({})', description: '' })),
    buildDelegateGateSpec(readDelegateGateSpec({ body: 'export default () => ({})', description: 'Wait for CI' })),
    buildDelegateGateSpec(readDelegateGateSpec({ body: 'export default () => ({})', pollIntervalSeconds: 60 })),
  ]
}

function connecting_the_entry_to_the_execute_node(this: Context) {
  this.drawing = OPS.addConnection(
    this.drawing,
    this.entry.outputs[0]!.id,
    nodeById(this.drawing, 'exec-1').inputs[0]!.id,
  )
}

function the_entry_is_connected_to_the_execute_node(this: Context) {
  connecting_the_entry_to_the_execute_node.call(this)
}

function connecting_the_execute_output_back_to_its_spare_input(this: Context) {
  const node = nodeById(this.drawing, 'exec-1')
  this.drawing = OPS.addConnection(this.drawing, node.outputs[0]!.id, node.inputs[1]!.id)
}

function connecting_the_second_back_to_the_first(this: Context) {
  const first = nodeById(this.drawing, 'exec-1')
  this.drawing = OPS.addConnection(
    this.drawing,
    nodeById(this.drawing, 'exec-2').outputs[0]!.id,
    first.inputs[1]!.id,
  )
}

function the_connected_port_has_a_transformer(this: Context) {
  const node = nodeById(this.drawing, 'exec-1')
  this.transformerPortId = node.inputs[0]!.id
  this.drawing = OPS.upsertNode(this.drawing, {
    ...node,
    definition: {
      style: 'execute-workflow',
      spec: buildExecuteWorkflowSpec({
        ...readExecuteWorkflowSpec(node.definition?.spec),
        inputTransformers: { [this.transformerPortId]: 'export function handler() {}' },
      }),
    },
  })
}

function removing_the_connected_port(this: Context) {
  this.drawing = OPS.removePort(this.drawing, 'exec-1', this.transformerPortId)
}

function removing_the_entry_and_output(this: Context) {
  const output = this.drawing.nodes.find(isWorkflowOutputNode)!
  this.drawing = OPS.removeNode(OPS.removeNode(this.drawing, this.entry.id), output.id)
}

function an_execute_node_with_two_typed_connected_inputs(this: Context) {
  this.first = {
    ...createExecuteWorkflowNode({ id: 'exec-1', x: 0, y: 0 }),
    inputs: [
      { id: 'in-a', name: 'in', schema: '{ a: string }' },
      { id: 'in-b', name: 'in2', schema: '{ b: number }' },
      { id: 'in-c', name: 'in3', schema: 'unknown' },
    ],
  }
}

function reading_the_connected_input_union(this: Context) {
  this.union = connectedInputUnion(this.first, [
    { id: 'c1', outputPortId: 'x', inputPortId: 'in-a' },
    { id: 'c2', outputPortId: 'y', inputPortId: 'in-b' },
  ])
}

function building_an_empty_execute_spec(this: Context) {
  this.spec = buildExecuteWorkflowSpec({
    workflowId: null,
    description: '  ',
    inputTransformers: { port: ' ' },
    outputTransformer: '',
  })
}

function round_tripping_a_full_execute_spec(this: Context) {
  this.spec = {
    workflowId: 'wf-1',
    description: 'Reviews the change',
    inputTransformers: { 'port-1': 'export function handler() {}' },
    outputTransformer: 'export function handler() {}',
  }
  this.roundTripped = buildExecuteWorkflowSpec(readExecuteWorkflowSpec(this.spec))
}

function a_workflow_with_typed_entry_and_output(this: Context) {
  const base = emptyDrawing('22222222-2222-2222-2222-222222222222', 'Review')
  this.workflow = {
    ...base,
    nodes: base.nodes.map((node) =>
      isWorkflowOutputNode(node)
        ? { ...node, inputs: [{ ...node.inputs[0]!, schema: '{ approved: boolean }' }] }
        : {
            ...node,
            definition: { style: 'work-item-input', spec: { inputSchema: '{ pr: string }' } },
          },
    ),
  }
}

function reading_the_sub_workflow_shape(this: Context) {
  this.shape = readSubWorkflowShape(this.workflow)
}

function execute_node_has_a_spare_input(this: Context) {
  const node = nodeById(this.drawing, 'exec-1')
  expect(node.inputs).toHaveLength(2)
  const connected = new Set(this.drawing.connections.map((c) => c.inputPortId))
  expect(connected.has(node.inputs[1]!.id)).toBe(false)
  expect(node.inputs[1]?.name).toBe('in2')
}

function connected_input_inherits_the_work_item_type(this: Context) {
  expect(nodeById(this.drawing, 'exec-1').inputs[0]?.schema).toBe(
    createDelegateWorkItemInputNode().outputs[0]!.schema,
  )
}

function the_self_loop_is_connected(this: Context) {
  const node = nodeById(this.drawing, 'exec-1')
  expect(this.drawing.connections).toHaveLength(2)
  expect(this.drawing.connections[1]).toMatchObject({
    outputPortId: node.outputs[0]!.id,
    inputPortId: node.inputs[1]!.id,
  })
}

function execute_node_has_a_new_spare_input_after_the_loop(this: Context) {
  const node = nodeById(this.drawing, 'exec-1')
  expect(node.inputs).toHaveLength(3)
  expect(node.inputs[1]?.schema).toBe(node.outputs[0]?.schema)
}

function the_cycle_is_connected(this: Context) {
  expect(this.drawing.connections).toHaveLength(3)
}

function first_node_has_a_spare_input(this: Context) {
  expect(nodeById(this.drawing, 'exec-1').inputs).toHaveLength(3)
}

function the_transformer_is_gone(this: Context) {
  const node = nodeById(this.drawing, 'exec-1')
  expect(node.inputs.some((port) => port.id === this.transformerPortId)).toBe(false)
  expect(readExecuteWorkflowSpec(node.definition?.spec).inputTransformers).toEqual({})
}

function execute_node_still_has_a_spare_input(this: Context) {
  expect(nodeById(this.drawing, 'exec-1').inputs).toHaveLength(1)
}

function static_nodes_remain(this: Context) {
  expect(this.drawing.nodes.map((node) => node.definition?.style)).toEqual([
    'work-item-input',
    'output',
    'execute-workflow',
  ])
}

function union_is_parenthesized(this: Context) {
  expect(this.union).toBe('({ a: string }) | ({ b: number })')
}

function execute_spec_is_empty(this: Context) {
  expect(this.spec).toEqual({})
}

function execute_spec_is_unchanged(this: Context) {
  expect(this.roundTripped).toEqual(this.spec)
}

function shape_has_input_and_output_types(this: Context) {
  expect(this.shape).toEqual({
    id: '22222222-2222-2222-2222-222222222222',
    name: 'Review',
    inputSchema: '{ pr: string }',
    outputSchema: '{ approved: boolean }',
  })
}

function both_gates_output_the_work_item_type(this: Context) {
  const workItem = normalizeTypeScript(createDelegateWorkItemInputNode().outputs[0]!.schema)
  expect(nodeById(this.drawing, 'gate-1').outputs[0]?.schema).toBe(workItem)
  expect(nodeById(this.drawing, 'gate-2').inputs[0]?.schema).toBe(workItem)
  expect(nodeById(this.drawing, 'gate-2').outputs[0]?.schema).toBe(workItem)
}

function the_first_gate_has_a_spare_input(this: Context) {
  const gate = nodeById(this.drawing, 'gate-1')
  expect(gate.inputs).toHaveLength(2)
  expect(gate.inputs[1]?.name).toBe('in2')
}

function the_first_gate_is_disconnected_and_unknown(this: Context) {
  const gate = nodeById(this.drawing, 'gate-1')
  expect(gate.inputs).toHaveLength(1)
  expect(this.drawing.connections).toHaveLength(1)
  expect(gate.outputs[0]?.schema).toBe('unknown')
  expect(nodeById(this.drawing, 'gate-2').outputs[0]?.schema).toBe('unknown')
}

function gate_specs_round_trip(this: Context) {
  expect(this.gateSpecs).toEqual([
    { body: 'export default () => ({})' },
    { body: 'export default () => ({})', description: 'Wait for CI' },
    { body: 'export default () => ({})', pollIntervalSeconds: 60 },
  ])
}

const nodeById = (drawing: WorkflowDrawing, id: string): WorkflowNode => {
  const node = drawing.nodes.find((candidate) => candidate.id === id)
  expect(node).toBeDefined()
  return node!
}
