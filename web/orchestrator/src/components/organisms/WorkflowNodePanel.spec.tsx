import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { ORCHESTRAION_NODE_IMAGE, createBlankNode } from '../../workflows/drawing'
import type { WorkflowNode } from '../../workflows/types'
import { WorkflowNodePanel } from './WorkflowNodePanel'

vi.mock('../../capabilities/useCapabilityLibrary', () => ({
  useCapabilityLibrary: () => ({
    status: 'ready',
    items: [
      {
        id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        name: 'Demo capability',
        hasPublishedSkill: true,
      },
    ],
  }),
}))

vi.mock('../../capabilities/api', () => ({
  createCapability: async () => undefined,
  saveDerivedSkill: async () => undefined,
  publishSkill: async () => undefined,
  getCapability: async () => ({
    id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    name: 'Demo capability',
    ask: 'Summarize the work item',
    hasPublishedSkill: true,
    currentSkillVersionId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
    hasUnsavedSkillDraft: false,
  }),
  listSkillVersions: async () => [
    {
      versionId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
      recordedAt: '2026-01-01T00:00:00Z',
      derivedAgainstCapabilityVersionId: 'cccccccc-cccc-cccc-cccc-cccccccccccc',
    },
  ],
}))

describe('WorkflowNodePanel', () => {
  withAspect(reset_page, reset_page)

  test('script nodes expose image and body fields instead of raw JSON', {
    given: {
      a_script_node,
    },
    when: {
      the_panel_renders,
    },
    then: {
      image_and_body_fields_are_shown,
      definition_json_textarea_is_absent,
      skills_section_is_absent,
    },
  })

  test('editing the body writes a structured script spec', {
    given: {
      a_script_node,
      the_panel_renders,
    },
    when: {
      the_body_is_changed,
    },
    then: {
      on_change_received_script_body,
    },
  })

  test('harness style exposes the primary skill and keeps skills editor', {
    given: {
      a_harness_node,
    },
    when: {
      the_panel_renders,
    },
    then: {
      primary_skill_is_shown,
      identity_field_is_absent,
      skills_section_is_shown,
      definition_json_textarea_is_absent,
    },
  })
})

type Context = {
  node: WorkflowNode
  onChange: ReturnType<typeof vi.fn<(node: WorkflowNode) => void>>
  onDraftDirty: ReturnType<typeof vi.fn<(dirty: boolean) => void>>
}

function reset_page(this: Context) {
  cleanup()
  this.onChange = vi.fn()
  this.onDraftDirty = vi.fn()
  this.node = createBlankNode({
    id: '22222222-2222-2222-2222-222222222222',
    x: 0,
    y: 0,
  })
}

function a_script_node(this: Context) {
  this.node = {
    ...createBlankNode({
      id: '22222222-2222-2222-2222-222222222222',
      name: 'Producer',
      x: 0,
      y: 0,
    }),
    definition: {
      style: 'script',
      spec: { image: ORCHESTRAION_NODE_IMAGE, body: 'return 1' },
    },
  }
}

function a_harness_node(this: Context) {
  this.node = {
    ...createBlankNode({
      id: '33333333-3333-3333-3333-333333333333',
      name: 'Agent',
      x: 0,
      y: 0,
    }),
    definition: {
      style: 'harness',
      spec: { primarySkill: { capabilityId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa' } },
    },
  }
}

function the_panel_renders(this: Context) {
  render(
    <WorkflowNodePanel
      node={this.node}
      onDraftDirty={this.onDraftDirty}
      onChange={this.onChange}
      onRemovePort={() => undefined}
      onDelete={() => undefined}
    />,
  )
}

function the_body_is_changed() {
  fireEvent.change(screen.getByDisplayValue('return 1'), {
    target: { value: 'return 2' },
  })
}

function image_and_body_fields_are_shown() {
  expect(screen.getByText('Image')).toBeInTheDocument()
  expect(screen.getByDisplayValue(ORCHESTRAION_NODE_IMAGE)).toBeInTheDocument()
  expect(screen.getByText('Body')).toBeInTheDocument()
  expect(screen.getByDisplayValue('return 1')).toBeInTheDocument()
}

function definition_json_textarea_is_absent() {
  expect(screen.queryByText('Definition spec (JSON)')).not.toBeInTheDocument()
}

function on_change_received_script_body(this: Context) {
  expect(this.onChange).toHaveBeenCalled()
  const last = this.onChange.mock.calls.at(-1)?.[0]
  expect(last?.definition).toEqual({
    style: 'script',
    spec: { image: ORCHESTRAION_NODE_IMAGE, body: 'return 2' },
  })
}

function primary_skill_is_shown() {
  expect(screen.getByText('Primary skill')).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Edit prompt' })).toHaveAttribute(
    'href',
    '/skills/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
  )
  expect(screen.queryByText('Body')).not.toBeInTheDocument()
}

function identity_field_is_absent() {
  expect(screen.queryByText('Identity')).not.toBeInTheDocument()
}

function skills_section_is_absent() {
  expect(screen.queryByText('Skills')).not.toBeInTheDocument()
}

function skills_section_is_shown() {
  expect(screen.getByText('Skills')).toBeInTheDocument()
}
