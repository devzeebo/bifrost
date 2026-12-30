import { cleanup, fireEvent, render, screen, type RenderResult } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import type { ProjectDetail } from '../../projects/types'
import { ProjectDetailsPanel } from './ProjectDetailsPanel'

describe('ProjectDetailsPanel', () => {
  withAspect(reset_panel, reset_panel)

  test('renames after the debounce once typing pauses', {
    given: {
      an_active_project,
    },
    when: {
      the_panel_renders,
      the_name_is_changed_to_orchestraion,
      four_hundred_ms_elapse,
    },
    then: {
      the_project_was_renamed_to_orchestraion,
    },
  })

  test('saves description after the debounce', {
    given: {
      an_active_project,
    },
    when: {
      the_panel_renders,
      the_description_is_changed,
      four_hundred_ms_elapse,
    },
    then: {
      the_description_was_saved,
    },
  })

  test('empty name shows validation and does not rename', {
    given: {
      an_active_project,
    },
    when: {
      the_panel_renders,
      the_name_is_cleared,
      four_hundred_ms_elapse,
    },
    then: {
      name_required_is_shown,
      the_project_was_not_renamed,
    },
  })

  test('in-progress description draft survives a name prop refresh', {
    given: {
      an_active_project,
    },
    when: {
      the_panel_renders,
      the_description_is_changed,
      the_name_is_changed_to_orchestraion,
      four_hundred_ms_elapse,
      the_saved_name_prop_refreshes,
    },
    then: {
      the_description_draft_is_still_shown,
      the_project_was_renamed_to_orchestraion,
    },
  })
})

type Context = {
  project: ProjectDetail
  view: RenderResult
  onRename: ReturnType<typeof vi.fn<(name: string) => Promise<void>>>
  onChangeDescription: ReturnType<typeof vi.fn<(description: string) => Promise<void>>>
  onArchive: ReturnType<typeof vi.fn<() => Promise<void>>>
  onRestore: ReturnType<typeof vi.fn<() => Promise<void>>>
}

function reset_panel(this: Context) {
  cleanup()
  vi.useRealTimers()
  this.onRename = vi.fn(async () => undefined)
  this.onChangeDescription = vi.fn(async () => undefined)
  this.onArchive = vi.fn(async () => undefined)
  this.onRestore = vi.fn(async () => undefined)
}

function an_active_project(this: Context) {
  this.project = {
    id: 'p1',
    name: 'Alpha',
    description: 'First draft',
    isArchived: false,
    repositoryIds: [],
  }
}

function the_panel_renders(this: Context) {
  vi.useFakeTimers()
  this.view = render(
    <ProjectDetailsPanel
      project={this.project}
      onRename={this.onRename}
      onChangeDescription={this.onChangeDescription}
      onArchive={this.onArchive}
      onRestore={this.onRestore}
    />,
  )
}

function the_name_is_changed_to_orchestraion() {
  fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Acme' } })
}

function the_name_is_cleared() {
  fireEvent.change(screen.getByLabelText('Name'), { target: { value: '   ' } })
}

function the_description_is_changed() {
  fireEvent.change(screen.getByLabelText('Description'), {
    target: { value: 'Updated notes' },
  })
}

async function four_hundred_ms_elapse() {
  await vi.advanceTimersByTimeAsync(400)
}

function the_saved_name_prop_refreshes(this: Context) {
  this.project = { ...this.project, name: 'Acme' }
  this.view.rerender(
    <ProjectDetailsPanel
      project={this.project}
      onRename={this.onRename}
      onChangeDescription={this.onChangeDescription}
      onArchive={this.onArchive}
      onRestore={this.onRestore}
    />,
  )
}

function the_project_was_renamed_to_orchestraion(this: Context) {
  expect(this.onRename).toHaveBeenCalledWith('Acme')
}

function the_description_was_saved(this: Context) {
  expect(this.onChangeDescription).toHaveBeenCalledWith('Updated notes')
}

function name_required_is_shown() {
  expect(screen.getByText('Name is required.')).toBeInTheDocument()
}

function the_project_was_not_renamed(this: Context) {
  expect(this.onRename).not.toHaveBeenCalled()
}

function the_description_draft_is_still_shown() {
  expect(screen.getByLabelText('Description')).toHaveValue('Updated notes')
}
