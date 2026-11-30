import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { describe, expect, vi, type Mock } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { publishSkill } from '../../capabilities/api'
import { DerivedSkillPanel } from './DerivedSkillPanel'

vi.mock('../../capabilities/api', () => ({
  compareSkillVersions: async () => {
    throw new Error('not used in this spec')
  },
  getSkillVersion: async () => {
    throw new Error('not used in this spec')
  },
  listSkillVersions: async () => [],
  publishSkill: vi.fn(async () => undefined),
  restoreSkillVersion: async () => undefined,
}))

const CAPABILITY_ID = '11111111-1111-1111-1111-111111111111'
const SAVED_VERSION = '22222222-2222-2222-2222-222222222222'

type Props = Parameters<typeof DerivedSkillPanel>[0]

describe('DerivedSkillPanel publish', () => {
  withAspect(reset_page, reset_page)

  test('publish is enabled for a saved skill that is not published yet', {
    given: {
      a_saved_unpublished_skill,
    },
    when: {
      the_panel_renders,
    },
    then: {
      publish_is_enabled,
    },
  })

  test('publish is disabled when the saved skill is already published', {
    given: {
      a_published_skill,
    },
    when: {
      the_panel_renders,
    },
    then: {
      publish_is_disabled,
    },
  })

  test('publish is disabled while the draft has unsaved changes', {
    given: {
      a_skill_with_unsaved_draft,
    },
    when: {
      the_panel_renders,
    },
    then: {
      publish_is_disabled,
    },
  })

  test('confirming publish calls the API and reloads the capability', {
    given: {
      a_saved_unpublished_skill,
    },
    when: {
      the_publish_is_confirmed,
    },
    then: {
      publish_was_requested,
      the_capability_was_reloaded,
    },
  })
})

type Context = {
  props: Props
  onRestored: Mock<() => Promise<void>>
  onPublished: Mock<() => Promise<void>>
}

function reset_page(this: Context) {
  cleanup()
  vi.mocked(publishSkill).mockClear()
  this.onRestored = vi.fn(async (): Promise<void> => undefined)
  this.onPublished = vi.fn(async (): Promise<void> => undefined)
  this.props = {
    capabilityId: CAPABILITY_ID,
    currentSkillVersionId: null,
    publishedSkillVersionId: null,
    skillMarkdown: '# Skill',
    hasUnsavedSkillDraft: false,
    isSkillStale: false,
    skillStaleLayers: { askChanged: false, criteriaChanged: false, evalsChanged: false },
    onRestored: async () => undefined,
    onPublished: async () => undefined,
  }
}

function a_saved_unpublished_skill(this: Context) {
  this.props = { ...this.props, currentSkillVersionId: SAVED_VERSION }
}

function a_published_skill(this: Context) {
  this.props = {
    ...this.props,
    currentSkillVersionId: SAVED_VERSION,
    publishedSkillVersionId: SAVED_VERSION,
  }
}

function a_skill_with_unsaved_draft(this: Context) {
  this.props = {
    ...this.props,
    currentSkillVersionId: SAVED_VERSION,
    hasUnsavedSkillDraft: true,
  }
}

function the_panel_renders(this: Context) {
  render(
    <DerivedSkillPanel
      {...this.props}
      onRestored={this.onRestored}
      onPublished={this.onPublished}
    />,
  )
}

async function the_publish_is_confirmed(this: Context) {
  the_panel_renders.call(this)
  fireEvent.click(screen.getByRole('button', { name: 'Publish' }))
  const confirm = screen.getAllByRole('button', { name: 'Publish' }).at(-1)
  if (!confirm) {
    throw new Error('publish confirmation button not found')
  }
  fireEvent.click(confirm)
  await waitFor(() => expect(this.onPublished).toHaveBeenCalled())
}

function publish_is_enabled() {
  expect(screen.getByRole('button', { name: 'Publish' })).toBeEnabled()
}

function publish_is_disabled() {
  expect(screen.getByRole('button', { name: 'Publish' })).toBeDisabled()
}

function publish_was_requested() {
  expect(publishSkill).toHaveBeenCalledWith({ id: CAPABILITY_ID })
}

function the_capability_was_reloaded(this: Context) {
  expect(this.onPublished).toHaveBeenCalledTimes(1)
}
