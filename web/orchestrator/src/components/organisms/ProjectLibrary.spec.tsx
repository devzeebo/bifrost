import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { ProjectLibrary } from './ProjectLibrary'

vi.mock('@tanstack/react-router', () => ({
  Link: ({
    children,
    className,
    to,
    params,
  }: {
    children: React.ReactNode
    className?: string
    to: string
    params?: { projectId: string }
  }) => (
    <a
      href={params?.projectId !== undefined ? to.replace('$projectId', params.projectId) : to}
      className={className}
    >
      {children}
    </a>
  ),
}))

describe('ProjectLibrary', () => {
  withAspect(reset_page, reset_page)

  test('empty library invites creation', {
    given: {
      no_projects,
    },
    when: {
      the_library_renders,
    },
    then: {
      the_empty_state_is_shown,
    },
  })

  test('lists name, description, and repository count', {
    given: {
      an_active_project,
    },
    when: {
      the_library_renders,
    },
    then: {
      the_project_row_links_to_the_project,
      the_repository_count_is_shown,
    },
  })

  test('archived projects are marked and can be restored', {
    given: {
      an_archived_project,
    },
    when: {
      the_library_renders_and_restore_is_clicked,
    },
    then: {
      the_archived_badge_is_shown,
      the_project_was_restored,
    },
  })

  test('archiving asks for confirmation first', {
    given: {
      an_active_project,
    },
    when: {
      the_library_renders_and_archive_is_confirmed,
    },
    then: {
      the_project_was_archived,
    },
  })
})

type Context = {
  items: Parameters<typeof ProjectLibrary>[0]['items']
  onArchive: ReturnType<typeof vi.fn<(id: string) => void>>
  onRestore: ReturnType<typeof vi.fn<(id: string) => void>>
}

function reset_page(this: Context) {
  cleanup()
  this.items = []
  this.onArchive = vi.fn<(id: string) => void>()
  this.onRestore = vi.fn<(id: string) => void>()
}

function no_projects(this: Context) {
  this.items = []
}

function an_active_project(this: Context) {
  this.items = [
    { id: 'p1', name: 'Bifrost', description: 'platform', isArchived: false, repositoryCount: 2 },
  ]
}

function an_archived_project(this: Context) {
  this.items = [
    { id: 'p2', name: 'Old', description: '', isArchived: true, repositoryCount: 1 },
  ]
}

const renderLibrary = (context: Context) => {
  render(
    <ProjectLibrary
      items={context.items}
      onArchive={context.onArchive}
      onRestore={context.onRestore}
    />,
  )
}

function the_library_renders(this: Context) {
  renderLibrary(this)
}

function the_library_renders_and_restore_is_clicked(this: Context) {
  renderLibrary(this)
  fireEvent.click(screen.getByRole('button', { name: 'Restore' }))
}

function the_library_renders_and_archive_is_confirmed(this: Context) {
  renderLibrary(this)
  fireEvent.click(screen.getByRole('button', { name: 'Archive' }))
  fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Archive' }))
}

function the_empty_state_is_shown() {
  expect(screen.getByText(/No projects yet/)).toBeInTheDocument()
}

function the_project_row_links_to_the_project() {
  expect(screen.getByRole('link', { name: /Bifrost/ })).toHaveAttribute('href', '/projects/p1')
  expect(screen.getByText('platform')).toBeInTheDocument()
}

function the_repository_count_is_shown() {
  expect(screen.getByText('2 repositories')).toBeInTheDocument()
}

function the_archived_badge_is_shown() {
  expect(screen.getByText('Archived')).toBeInTheDocument()
  expect(screen.getByText('1 repository')).toBeInTheDocument()
}

function the_project_was_restored(this: Context) {
  expect(this.onRestore).toHaveBeenCalledWith('p2')
}

function the_project_was_archived(this: Context) {
  expect(this.onArchive).toHaveBeenCalledWith('p1')
}
