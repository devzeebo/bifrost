import { describe, expect } from 'vitest'
import test from 'vitest-gwt'
import {
  addConnection,
  ORCHESTRAION_NODE_IMAGE,
  buildHarnessSpec,
  buildScriptSpec,
  definitionForStyle,
  emptyDrawing,
  isDrawingDirty,
  isWorkflowOutputNode,
  moveNode,
  nextUniquePortName,
  readHarnessSpec,
  readScriptSpec,
  readSkills,
  removeConnection,
  removeNode,
  removePort,
  snapshotDrawing,
} from './drawing'
import type { WorkflowDrawing, WorkflowNode } from './types'

describe('workflow drawing', () => {
  test('isDrawingDirty is false for the baseline snapshot', {
    given: {
      an_empty_drawing,
      a_baseline_from_the_drawing,
    },
    when: {
      checking_dirty,
    },
    then: {
      dirty_is_false,
    },
  })

  test('isDrawingDirty is true after a node move', {
    given: {
      a_drawing_with_one_node,
      a_baseline_from_the_drawing,
      the_node_is_moved,
    },
    when: {
      checking_dirty,
    },
    then: {
      dirty_is_true,
    },
  })

  test('removeNode drops connections that touch its ports', {
    given: {
      a_drawing_with_linked_nodes,
    },
    when: {
      removing_the_producer,
    },
    then: {
      connections_are_gone,
    },
  })

  test('removePort drops connections that touch that port', {
    given: {
      a_drawing_with_linked_nodes,
    },
    when: {
      removing_the_producer_output,
    },
    then: {
      connections_are_gone_but_nodes_remain,
    },
  })

  test('addConnection is idempotent for the same port pair', {
    given: {
      a_drawing_with_linked_nodes,
    },
    when: {
      adding_the_same_connection_again,
    },
    then: {
      only_one_connection_remains,
    },
  })

  test('addConnection replaces an existing wire into the same input', {
    given: {
      a_drawing_with_two_producers_and_one_linked_input,
    },
    when: {
      reconnecting_the_input_from_the_other_output,
    },
    then: {
      only_the_new_output_feeds_the_input,
    },
  })

  test('addConnection rejects a node feeding itself', {
    given: {
      a_drawing_with_one_self_connectable_node,
    },
    when: {
      connecting_the_node_to_itself,
    },
    then: {
      no_connections_exist,
    },
  })

  test('nextUniquePortName uses the base when free', {
    given: {
      existing_ports_named_out_only,
    },
    when: {
      picking_next_in_name,
    },
    then: {
      next_port_name_is_in,
    },
  })

  test('nextUniquePortName increments when the base is taken', {
    given: {
      existing_ports_named_in_and_in2,
    },
    when: {
      picking_next_in_name,
    },
    then: {
      next_port_name_is_in3,
    },
  })

  test('emptyDrawing seeds the work-item-input and output nodes', {
    given: {
      an_empty_drawing,
    },
    then: {
      drawing_has_only_the_static_nodes,
    },
  })

  test('removeNode leaves the work-item-input in place', {
    given: {
      an_empty_drawing,
    },
    when: {
      removing_the_work_item_input,
    },
    then: {
      drawing_has_only_the_static_nodes,
    },
  })

  test('removeNode leaves the output node in place', {
    given: {
      an_empty_drawing,
    },
    when: {
      removing_the_output_node,
    },
    then: {
      drawing_has_only_the_static_nodes,
    },
  })

  test('removePort leaves the output port in place', {
    given: {
      an_empty_drawing,
    },
    when: {
      removing_the_output_port,
    },
    then: {
      output_node_keeps_its_port,
    },
  })

  test('output port inherits the schema of the port feeding it', {
    given: {
      a_drawing_with_a_typed_producer_and_output,
    },
    when: {
      connecting_the_producer_to_the_output,
    },
    then: {
      output_port_schema_is_the_producer_schema,
    },
  })

  test('output port falls back to unknown when disconnected', {
    given: {
      a_drawing_with_a_typed_producer_and_output,
      the_producer_is_connected_to_the_output,
    },
    when: {
      removing_the_output_connection,
    },
    then: {
      output_port_schema_is_unknown,
    },
  })

  test('buildScriptSpec writes image and body only', {
    when: {
      building_a_script_spec,
    },
    then: {
      script_spec_has_image_and_body_only,
    },
  })

  test('readScriptSpec defaults missing fields', {
    when: {
      reading_an_empty_script_spec,
    },
    then: {
      script_fields_use_defaults,
    },
  })

  test('buildHarnessSpec omits empty primary skill and skills', {
    when: {
      building_an_empty_harness_spec,
    },
    then: {
      harness_spec_is_empty_object,
    },
  })

  test('buildHarnessSpec writes primary skill and supporting skills', {
    when: {
      building_a_harness_spec_with_primary_skill,
    },
    then: {
      harness_spec_has_primary_skill_and_skills,
    },
  })

  test('definitionForStyle to harness starts with an empty spec', {
    when: {
      switching_definition_to_harness,
    },
    then: {
      harness_definition_is_empty,
    },
  })

  test('definitionForStyle to script has default image and body and no skills', {
    when: {
      switching_definition_to_script,
    },
    then: {
      script_definition_has_defaults_only,
    },
  })

  test('readSkills ignores incomplete skill entries', {
    when: {
      reading_skills_with_invalid_entries,
    },
    then: {
      only_valid_skills_remain,
    },
  })
})

type Context = {
  drawing: WorkflowDrawing
  baseline: string | null
  dirty: boolean
  producer: WorkflowNode
  otherProducer: WorkflowNode
  consumer: WorkflowNode
  previousSpec: unknown
  builtSpec: Record<string, unknown>
  scriptFields: ReturnType<typeof readScriptSpec>
  harnessFields: ReturnType<typeof readHarnessSpec>
  skills: ReturnType<typeof readSkills>
  nextDefinition: ReturnType<typeof definitionForStyle>
  existingPortNames: readonly { readonly name: string }[]
  nextPortName: string
}

function an_empty_drawing(this: Context) {
  this.drawing = emptyDrawing('11111111-1111-1111-1111-111111111111')
}

function existing_ports_named_out_only(this: Context) {
  this.existingPortNames = [{ name: 'out' }]
}

function existing_ports_named_in_and_in2(this: Context) {
  this.existingPortNames = [{ name: 'in' }, { name: 'in2' }]
}

function picking_next_in_name(this: Context) {
  this.nextPortName = nextUniquePortName('in', this.existingPortNames)
}

function next_port_name_is_in(this: Context) {
  expect(this.nextPortName).toBe('in')
}

function next_port_name_is_in3(this: Context) {
  expect(this.nextPortName).toBe('in3')
}

function removing_the_work_item_input(this: Context) {
  const entry = this.drawing.nodes[0]
  expect(entry).toBeDefined()
  this.drawing = removeNode(this.drawing, entry!.id)
}

function removing_the_output_node(this: Context) {
  this.drawing = removeNode(this.drawing, outputNodeOf(this.drawing).id)
}

function removing_the_output_port(this: Context) {
  const output = outputNodeOf(this.drawing)
  this.drawing = removePort(this.drawing, output.id, output.inputs[0]!.id)
}

function drawing_has_only_the_static_nodes(this: Context) {
  expect(this.drawing.nodes.map((node) => node.definition?.style)).toEqual([
    'work-item-input',
    'output',
  ])
  expect(this.drawing.connections).toEqual([])
}

function output_node_keeps_its_port(this: Context) {
  expect(outputNodeOf(this.drawing).inputs.map((port) => port.name)).toEqual(['output'])
}

function a_drawing_with_a_typed_producer_and_output(this: Context) {
  this.producer = {
    id: '22222222-2222-2222-2222-222222222222',
    name: 'A',
    position: { x: 0, y: 0 },
    inputs: [],
    outputs: [{ id: 'out-1', name: 'out', schema: '{ summary: string }' }],
    definition: { style: 'script', spec: { image: 'orchestraion/node', body: '' } },
  }
  const base = emptyDrawing('11111111-1111-1111-1111-111111111111')
  this.drawing = { ...base, nodes: [...base.nodes, this.producer] }
}

function connecting_the_producer_to_the_output(this: Context) {
  this.drawing = addConnection(this.drawing, 'out-1', outputNodeOf(this.drawing).inputs[0]!.id)
}

function the_producer_is_connected_to_the_output(this: Context) {
  connecting_the_producer_to_the_output.call(this)
}

function removing_the_output_connection(this: Context) {
  this.drawing = removeConnection(this.drawing, this.drawing.connections[0]!.id)
}

function output_port_schema_is_the_producer_schema(this: Context) {
  expect(outputNodeOf(this.drawing).inputs[0]?.schema).toBe('{ summary: string }')
}

function output_port_schema_is_unknown(this: Context) {
  expect(outputNodeOf(this.drawing).inputs[0]?.schema).toBe('unknown')
}

const outputNodeOf = (drawing: WorkflowDrawing): WorkflowNode => {
  const node = drawing.nodes.find(isWorkflowOutputNode)
  expect(node).toBeDefined()
  return node!
}

function a_drawing_with_one_node(this: Context) {
  this.producer = {
    id: '22222222-2222-2222-2222-222222222222',
    name: 'A',
    position: { x: 0, y: 0 },
    inputs: [],
    outputs: [{ id: 'out-1', name: 'out', schema: 'unknown' }],
    definition: { style: 'script', spec: { image: 'orchestraion/node', body: '' } },
  }
  this.drawing = {
    ...emptyDrawing('11111111-1111-1111-1111-111111111111'),
    nodes: [this.producer],
  }
}

function a_drawing_with_linked_nodes(this: Context) {
  this.producer = {
    id: '22222222-2222-2222-2222-222222222222',
    name: 'A',
    position: { x: 0, y: 0 },
    inputs: [],
    outputs: [{ id: 'out-1', name: 'out', schema: 'unknown' }],
    definition: { style: 'script', spec: { image: 'orchestraion/node', body: '' } },
  }
  this.consumer = {
    id: '33333333-3333-3333-3333-333333333333',
    name: 'B',
    position: { x: 200, y: 0 },
    inputs: [{ id: 'in-1', name: 'in', schema: 'unknown' }],
    outputs: [],
    definition: { style: 'script', spec: { image: 'orchestraion/node', body: '' } },
  }
  this.drawing = {
    ...emptyDrawing('11111111-1111-1111-1111-111111111111'),
    nodes: [this.producer, this.consumer],
    connections: [
      {
        id: 'conn-1',
        outputPortId: 'out-1',
        inputPortId: 'in-1',
      },
    ],
  }
}

function a_baseline_from_the_drawing(this: Context) {
  this.baseline = snapshotDrawing(this.drawing)
}

function the_node_is_moved(this: Context) {
  this.drawing = moveNode(this.drawing, this.producer.id, 40, 50)
}

function checking_dirty(this: Context) {
  this.dirty = isDrawingDirty(this.drawing, this.baseline)
}

function removing_the_producer(this: Context) {
  this.drawing = removeNode(this.drawing, this.producer.id)
}

function removing_the_producer_output(this: Context) {
  this.drawing = removePort(this.drawing, this.producer.id, 'out-1')
}

function a_drawing_with_two_producers_and_one_linked_input(this: Context) {
  a_drawing_with_linked_nodes.call(this)
  this.otherProducer = {
    id: '44444444-4444-4444-4444-444444444444',
    name: 'C',
    position: { x: 0, y: 120 },
    inputs: [],
    outputs: [{ id: 'out-2', name: 'out', schema: 'unknown' }],
    definition: { style: 'script', spec: { image: 'orchestraion/node', body: '' } },
  }
  this.drawing = {
    ...this.drawing,
    nodes: [...this.drawing.nodes, this.otherProducer],
  }
}

function adding_the_same_connection_again(this: Context) {
  this.drawing = addConnection(this.drawing, 'out-1', 'in-1')
}

function reconnecting_the_input_from_the_other_output(this: Context) {
  this.drawing = addConnection(this.drawing, 'out-2', 'in-1')
}

function a_drawing_with_one_self_connectable_node(this: Context) {
  this.producer = {
    id: '22222222-2222-2222-2222-222222222222',
    name: 'A',
    position: { x: 0, y: 0 },
    inputs: [{ id: 'in-1', name: 'in', schema: 'unknown' }],
    outputs: [{ id: 'out-1', name: 'out', schema: 'unknown' }],
    definition: { style: 'script', spec: { image: 'orchestraion/node', body: '' } },
  }
  this.drawing = {
    ...emptyDrawing('11111111-1111-1111-1111-111111111111'),
    nodes: [this.producer],
  }
}

function connecting_the_node_to_itself(this: Context) {
  this.drawing = addConnection(this.drawing, 'out-1', 'in-1')
}

function dirty_is_false(this: Context) {
  expect(this.dirty).toBe(false)
}

function dirty_is_true(this: Context) {
  expect(this.dirty).toBe(true)
}

function connections_are_gone(this: Context) {
  expect(this.drawing.nodes).toHaveLength(1)
  expect(this.drawing.connections).toEqual([])
}

function connections_are_gone_but_nodes_remain(this: Context) {
  expect(this.drawing.nodes).toHaveLength(2)
  expect(this.drawing.nodes.find((node) => node.id === this.producer.id)?.outputs).toEqual([])
  expect(this.drawing.connections).toEqual([])
}

function only_one_connection_remains(this: Context) {
  expect(this.drawing.connections).toHaveLength(1)
}

function only_the_new_output_feeds_the_input(this: Context) {
  expect(this.drawing.connections).toHaveLength(1)
  expect(this.drawing.connections[0]).toMatchObject({
    outputPortId: 'out-2',
    inputPortId: 'in-1',
  })
}

function no_connections_exist(this: Context) {
  expect(this.drawing.connections).toEqual([])
}

function building_a_script_spec(this: Context) {
  this.builtSpec = buildScriptSpec({
    image: ORCHESTRAION_NODE_IMAGE,
    body: 'console.log(1)',
  })
}

function script_spec_has_image_and_body_only(this: Context) {
  expect(this.builtSpec).toEqual({
    image: ORCHESTRAION_NODE_IMAGE,
    body: 'console.log(1)',
  })
}

function reading_an_empty_script_spec(this: Context) {
  this.scriptFields = readScriptSpec(null)
}

function script_fields_use_defaults(this: Context) {
  expect(this.scriptFields).toEqual({
    image: ORCHESTRAION_NODE_IMAGE,
    body: '',
  })
}

function building_an_empty_harness_spec(this: Context) {
  this.builtSpec = buildHarnessSpec({ primarySkill: null, skills: [] })
}

function harness_spec_is_empty_object(this: Context) {
  expect(this.builtSpec).toEqual({})
}

function building_a_harness_spec_with_primary_skill(this: Context) {
  this.builtSpec = buildHarnessSpec({
    primarySkill: { capabilityId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa' },
    skills: [
      {
        capabilityId: 'cccccccc-cccc-cccc-cccc-cccccccccccc',
        skillVersionId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
      },
    ],
  })
}

function harness_spec_has_primary_skill_and_skills(this: Context) {
  expect(this.builtSpec).toEqual({
    primarySkill: { capabilityId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa' },
    skills: [
      {
        capabilityId: 'cccccccc-cccc-cccc-cccc-cccccccccccc',
        skillVersionId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
      },
    ],
  })
  expect(readHarnessSpec(this.builtSpec).primarySkill).toEqual({
    capabilityId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
  })
}

function switching_definition_to_harness(this: Context) {
  this.nextDefinition = definitionForStyle('harness')
}

function harness_definition_is_empty(this: Context) {
  expect(this.nextDefinition).toEqual({ style: 'harness', spec: {} })
}

function switching_definition_to_script(this: Context) {
  this.nextDefinition = definitionForStyle('script')
}

function script_definition_has_defaults_only(this: Context) {
  expect(this.nextDefinition).toEqual({
    style: 'script',
    spec: { image: ORCHESTRAION_NODE_IMAGE, body: '' },
  })
}

function reading_skills_with_invalid_entries(this: Context) {
  this.skills = readSkills({
    skills: [
      { capabilityId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa' },
      { capabilityId: '' },
      { skillVersionId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb' },
      'nope',
    ],
  })
}

function only_valid_skills_remain(this: Context) {
  expect(this.skills).toEqual([{ capabilityId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa' }])
}
