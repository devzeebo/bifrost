import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import {
  createExecuteWorkflowNode,
  DEFAULT_INPUT_TRANSFORMER,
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
