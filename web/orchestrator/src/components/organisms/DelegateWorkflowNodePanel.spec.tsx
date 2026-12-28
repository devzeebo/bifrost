import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import {
  createDelegateGateNode,
  createExecuteWorkflowNode,
  DEFAULT_DELEGATE_GATE_BODY,
  DEFAULT_INPUT_TRANSFORMER,
  readDelegateGateSpec,
  readExecuteWorkflowSpec,
} from '../../delegateWorkflows/drawing'
import type { WorkflowDrawing, WorkflowNode } from '../../workflows/types'
import { DelegateWorkflowNodePanel } from './DelegateWorkflowNodePanel'

vi.mock('../../workflows/useWorkflowLibrary', () => ({
  useWorkflowLibrary: () => ({
    status: 'ready',
    items: [
      {
        id: 'wf-review',
        name: 'Review',
        source: { repository: 'repo', subpath: 'workflows/review', ref: 'main' },
        headVersion: 1,
        publishedVersion: 1,
        hasUnpublishedChanges: false,
      },
    ],
  }),
}))

vi.mock('../../delegateWorkflows/useSubWorkflowShape', () => ({
  useSubWorkflowShape: (workflowId: string | null) =>
    workflowId === null
      ? { status: 'none' }
      : {
          status: 'ready',
          shape: {
            id: workflowId,
            name: 'Review',
            inputSchema: '{ pr: string }',
            outputSchema: '{ approved: boolean }',
          },
        },
}))

describe('DelegateWorkflowNodePanel', () => {
  withAspect(reset_page, reset_page)

  test('connected input ports each get their own transformer', {
    given: {
      an_execute_node_with_two_connected_inputs_and_a_spare,
    },
    when: {
      the_panel_renders,
    },
    then: {
      a_transformer_is_shown_per_connected_port,
      the_output_transformer_input_is_the_union,
    },
  })

  test('adding a transformer writes it under its port id', {
    given: {
      an_execute_node_with_two_connected_inputs_and_a_spare,
      the_panel_renders,
    },
    when: {
      adding_the_first_ports_transformer,
    },
    then: {
      on_change_received_the_port_transformer,
    },
  })

  test('picking a workflow names the node after it', {
    given: {
      an_execute_node_with_two_connected_inputs_and_a_spare,
      the_panel_renders,
    },
    when: {
      picking_the_review_workflow,
    },
    then: {
      on_change_received_the_workflow,
    },
  })

  test('without an output transformer the out port inherits the workflow output', {
    given: {
      an_execute_node_with_a_picked_workflow,
    },
    when: {
      the_panel_renders,
    },
    then: {
      on_change_received_the_inherited_output_type,
    },
  })

  test('a gate shows its script, routing hint, and inherited types', {
    given: {
      a_gate_with_a_connected_input,
    },
    when: {
      the_panel_renders,
    },
    then: {
      the_gate_panel_shows_its_script_and_types,
    },
  })

  test('editing the gate script and hint writes them to the spec', {
    given: {
      a_gate_with_a_connected_input,
      the_panel_renders,
    },
    when: {
      editing_the_gate_script_and_hint,
    },
    then: {
      on_change_received_the_gate_spec,
    },
  })

  test('setting the re-check interval writes it to the spec', {
    given: {
      a_gate_with_a_connected_input,
      the_panel_renders,
    },
    when: {
      setting_the_re_check_interval_to_60,
    },
    then: {
      on_change_received_a_60_second_interval,
    },
  })

  test('an out-of-range re-check interval is flagged', {
    given: {
      a_gate_with_a_connected_input,
      the_gate_re_checks_every_0_seconds,
    },
    when: {
      the_panel_renders,
    },
    then: {
      the_interval_problem_is_shown,
    },
  })

  test('removing a port asks the editor to drop it', {
    given: {
      an_execute_node_with_two_connected_inputs_and_a_spare,
      the_panel_renders,
    },
    when: {
      removing_the_first_port,
    },
    then: {
      on_remove_port_received_the_first_port,
    },
  })
})

type Context = {
  node: WorkflowNode
  drawing: WorkflowDrawing
  onChange: ReturnType<typeof vi.fn<(node: WorkflowNode) => void>>
  onRemovePort: ReturnType<typeof vi.fn<(portId: string) => void>>
}

function reset_page(this: Context) {
  cleanup()
  this.onChange = vi.fn()
  this.onRemovePort = vi.fn()
}

function an_execute_node_with_two_connected_inputs_and_a_spare(this: Context) {
  this.node = {
    ...createExecuteWorkflowNode({ id: 'exec-1', x: 0, y: 0 }),
    inputs: [
      { id: 'in-a', name: 'in', schema: '{ a: string }' },
      { id: 'in-b', name: 'in2', schema: '{ b: number }' },
      { id: 'in-c', name: 'in3', schema: 'unknown' },
    ],
  }
  this.drawing = {
    id: 'dw-1',
    name: 'Loop',
    nodes: [this.node],
    connections: [
      { id: 'c1', outputPortId: 'x', inputPortId: 'in-a' },
      { id: 'c2', outputPortId: 'y', inputPortId: 'in-b' },
    ],
  }
}

function an_execute_node_with_a_picked_workflow(this: Context) {
  an_execute_node_with_two_connected_inputs_and_a_spare.call(this)
  this.node = {
    ...this.node,
    definition: { style: 'execute-workflow', spec: { workflowId: 'wf-review' } },
  }
  this.drawing = { ...this.drawing, nodes: [this.node] }
}

function a_gate_with_a_connected_input(this: Context) {
  const gate = createDelegateGateNode({ id: 'gate-1', x: 0, y: 0 })
  this.node = {
    ...gate,
    inputs: [
      { id: 'in-a', name: 'in', schema: '{ pr: number }' },
      { id: 'in-b', name: 'in2', schema: 'unknown' },
    ],
    outputs: [{ ...gate.outputs[0]!, schema: '{ pr: number }' }],
  }
  this.drawing = {
    id: 'dw-1',
    name: 'Gated',
    nodes: [this.node],
    connections: [{ id: 'c1', outputPortId: 'x', inputPortId: 'in-a' }],
  }
}

function the_panel_renders(this: Context) {
  render(
    <DelegateWorkflowNodePanel
      node={this.node}
      drawing={this.drawing}
      disabled={false}
      onDraftDirty={() => {}}
      onChange={this.onChange}
      onRemovePort={this.onRemovePort}
      onDelete={() => {}}
    />,
  )
}

function adding_the_first_ports_transformer() {
  fireEvent.click(screen.getAllByRole('button', { name: 'Add transformer' })[0]!)
}

function picking_the_review_workflow() {
  fireEvent.change(screen.getByLabelText('Workflow'), { target: { value: 'wf-review' } })
}

function removing_the_first_port() {
  fireEvent.click(screen.getAllByRole('button', { name: 'Remove port' })[0]!)
}

function editing_the_gate_script_and_hint() {
  fireEvent.change(screen.getByLabelText('Gate script'), {
    target: { value: 'export default () => ({ ready: false })' },
  })
  fireEvent.change(screen.getByPlaceholderText(/When should this gate be next/), {
    target: { value: 'Wait for CI' },
  })
}

function the_gate_panel_shows_its_script_and_types() {
  const panel = document.querySelector('[data-gate-panel]')
  expect(panel).not.toBeNull()
  expect((screen.getByLabelText('Gate script') as HTMLTextAreaElement).value).toBe(DEFAULT_DELEGATE_GATE_BODY)
  expect(panel?.textContent).toContain('out type (inherited)')
  expect(panel?.textContent).toContain('pr: number')
  expect(panel?.textContent).toContain("navigate: 'decide'")
  expect(panel?.textContent).toContain('allowed: [...]')
}

function on_change_received_the_gate_spec(this: Context) {
  const [scriptEdit, hintEdit] = this.onChange.mock.calls.map(([node]) =>
    readDelegateGateSpec(node.definition?.spec),
  )
  expect(scriptEdit?.body).toBe('export default () => ({ ready: false })')
  expect(hintEdit?.description).toBe('Wait for CI')
}

function setting_the_re_check_interval_to_60() {
  fireEvent.change(screen.getByLabelText('Re-check every (seconds)'), { target: { value: '60' } })
}

function on_change_received_a_60_second_interval(this: Context) {
  const [edit] = this.onChange.mock.calls.map(([node]) => readDelegateGateSpec(node.definition?.spec))
  expect(edit?.pollIntervalSeconds).toBe(60)
  expect(edit?.body).toBe(DEFAULT_DELEGATE_GATE_BODY)
}

function the_gate_re_checks_every_0_seconds(this: Context) {
  this.node = {
    ...this.node,
    definition: {
      style: this.node.definition!.style,
      spec: { body: DEFAULT_DELEGATE_GATE_BODY, pollIntervalSeconds: 0 },
    },
  }
}

function the_interval_problem_is_shown() {
  expect(document.querySelector('[data-gate-panel]')?.textContent).toContain(
    'Use a whole number of seconds from 1 to 3600.',
  )
}

function a_transformer_is_shown_per_connected_port() {
  expect(screen.getByLabelText('Input transformer for in')).toBeInTheDocument()
  expect(screen.getByLabelText('Input transformer for in2')).toBeInTheDocument()
  expect(screen.queryByLabelText('Input transformer for in3')).not.toBeInTheDocument()
}

function the_output_transformer_input_is_the_union() {
  const section = document.querySelector('[data-output-transformer]')
  expect(section?.textContent).toContain('a: string')
  expect(section?.textContent).toContain('b: number')
}

function on_change_received_the_port_transformer(this: Context) {
  const next = this.onChange.mock.calls.at(-1)?.[0]
  expect(readExecuteWorkflowSpec(next?.definition?.spec).inputTransformers).toEqual({
    'in-a': DEFAULT_INPUT_TRANSFORMER,
  })
}

function on_change_received_the_workflow(this: Context) {
  const next = this.onChange.mock.calls.at(-1)?.[0]
  expect(next?.name).toBe('Review')
  expect(readExecuteWorkflowSpec(next?.definition?.spec).workflowId).toBe('wf-review')
}

function on_change_received_the_inherited_output_type(this: Context) {
  const next = this.onChange.mock.calls.at(-1)?.[0]
  expect(next?.outputs[0]?.schema).toBe('{ approved: boolean }')
}

function on_remove_port_received_the_first_port(this: Context) {
  expect(this.onRemovePort).toHaveBeenCalledWith('in-a')
}
