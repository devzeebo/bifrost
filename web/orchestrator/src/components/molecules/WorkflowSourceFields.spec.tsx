import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useState } from 'react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import {
  WorkflowSourceFields,
  emptySourceDraft,
  parseSourceDraft,
  type WorkflowSourceDraft,
} from './WorkflowSourceFields'

describe('WorkflowSourceFields', () => {
  withAspect(reset_page, reset_page)

  test('a custom URL needs a repository and a ref', {
    given: {
      a_custom_draft_without_a_ref,
    },
    when: {
      the_draft_is_parsed,
    },
    then: {
      the_ref_is_required,
    },
  })

  test('a custom URL is trimmed and parsed', {
    given: {
      a_complete_custom_draft,
    },
    when: {
      the_draft_is_parsed,
    },
    then: {
      the_trimmed_url_source_is_returned,
    },
  })

  test('a registered repository only needs a subpath', {
    given: {
      a_registered_repository_draft_without_a_ref,
    },
    when: {
      the_draft_is_parsed,
    },
    then: {
      the_source_carries_only_the_repository_id,
    },
  })

  test('an explicit ref is kept for a registered repository', {
    given: {
      a_registered_repository_draft_with_a_ref,
    },
    when: {
      the_draft_is_parsed,
    },
    then: {
      the_source_carries_the_ref,
    },
  })

  test('choosing a registered repository replaces the URL field', {
    given: {
      registered_repositories,
    },
    when: {
      the_fields_render_and_a_repository_is_chosen,
    },
    then: {
      the_url_field_is_replaced_by_the_repository_url,
      the_ref_placeholder_is_the_default_branch,
      the_draft_holds_the_repository_id,
    },
  })

  test('without registered repositories only the URL field is offered', {
    given: {
      no_registered_repositories,
    },
    when: {
      the_fields_render,
    },
    then: {
      no_repository_picker_is_shown,
      the_url_field_is_shown,
    },
  })

  test('a failed repository list shows the error and keeps the URL field', {
    given: {
      a_repository_list_that_fails,
    },
    when: {
      the_fields_render,
    },
    then: {
      the_repository_load_error_is_shown,
      no_repository_picker_is_shown,
      the_url_field_is_shown,
    },
  })
})

type Context = {
  draft: WorkflowSourceDraft
  repositories: readonly { id: string; name: string; url: string; defaultBranch: string }[]
  listError: string | null
  parsed: ReturnType<typeof parseSourceDraft>
  latest: WorkflowSourceDraft | null
}

function reset_page(this: Context) {
  cleanup()
  vi.unstubAllGlobals()
  this.draft = emptySourceDraft
  this.repositories = []
  this.listError = null
  this.latest = null
}

function a_custom_draft_without_a_ref(this: Context) {
  this.draft = { ...emptySourceDraft, repository: 'git@example.com:flows.git' }
}

function a_complete_custom_draft(this: Context) {
  this.draft = {
    ...emptySourceDraft,
    repository: ' git@example.com:flows.git ',
    subpath: ' flows/a ',
    ref: ' main ',
  }
}

function a_registered_repository_draft_without_a_ref(this: Context) {
  this.draft = { ...emptySourceDraft, repositoryId: 'r1', subpath: 'flows/a' }
}

function a_registered_repository_draft_with_a_ref(this: Context) {
  this.draft = { ...emptySourceDraft, repositoryId: 'r1', subpath: 'flows/a', ref: 'release' }
}

function registered_repositories(this: Context) {
  this.repositories = [
    { id: 'r1', name: 'Flows', url: 'https://git.example.com/flows.git', defaultBranch: 'trunk' },
  ]
}

function no_registered_repositories(this: Context) {
  this.repositories = []
}

function a_repository_list_that_fails(this: Context) {
  this.listError = 'Projects is down'
}

function the_draft_is_parsed(this: Context) {
  this.parsed = parseSourceDraft(this.draft)
}

async function the_fields_render(this: Context) {
  await renderFields(this)
}

async function the_fields_render_and_a_repository_is_chosen(this: Context) {
  await renderFields(this)
  fireEvent.change(await screen.findByLabelText('Repository'), {
    target: { value: 'r1' },
  })
}

const renderFields = async (context: Context) => {
  const items = context.repositories
  const listError = context.listError
  vi.stubGlobal(
    'fetch',
    vi.fn(async () => {
      if (listError !== null) {
        return new Response(JSON.stringify({ detail: listError }), { status: 500 })
      }
      return new Response(JSON.stringify({ items }), { status: 200 })
    }),
  )
  const Harness = () => {
    const [draft, setDraft] = useState(context.draft)
    context.latest = draft
    return <WorkflowSourceFields value={draft} disabled={false} onChange={setDraft} />
  }
  render(<Harness />)
  await vi.waitFor(() => {
    expect(globalThis.fetch).toHaveBeenCalled()
  })
  if (listError !== null) {
    await screen.findByText(listError)
    return
  }
  if (items.length > 0) {
    await screen.findByRole('combobox', { name: 'Repository' })
  } else {
    await screen.findByLabelText('Repository')
  }
}

function the_ref_is_required(this: Context) {
  expect(this.parsed).toEqual({ error: 'Branch or tag is required.' })
}

function the_trimmed_url_source_is_returned(this: Context) {
  expect(this.parsed).toEqual({
    source: { repository: 'git@example.com:flows.git', subpath: 'flows/a', ref: 'main' },
  })
}

function the_source_carries_only_the_repository_id(this: Context) {
  expect(this.parsed).toEqual({ source: { repositoryId: 'r1', subpath: 'flows/a' } })
}

function the_source_carries_the_ref(this: Context) {
  expect(this.parsed).toEqual({
    source: { repositoryId: 'r1', subpath: 'flows/a', ref: 'release' },
  })
}

function the_url_field_is_replaced_by_the_repository_url() {
  expect(screen.queryByLabelText('URL')).not.toBeInTheDocument()
  expect(screen.getByRole('combobox', { name: 'Repository' })).toBeInTheDocument()
  expect(screen.getByText('https://git.example.com/flows.git')).toBeInTheDocument()
}

function the_ref_placeholder_is_the_default_branch() {
  expect(screen.getByLabelText('Branch or tag (optional)')).toHaveAttribute('placeholder', 'trunk')
}

function the_draft_holds_the_repository_id(this: Context) {
  expect(this.latest?.repositoryId).toBe('r1')
}

function no_repository_picker_is_shown() {
  expect(screen.queryByRole('combobox', { name: 'Repository' })).not.toBeInTheDocument()
}

function the_url_field_is_shown() {
  expect(screen.getByLabelText('Repository')).toBeInTheDocument()
}

function the_repository_load_error_is_shown() {
  expect(screen.getByText('Projects is down')).toBeInTheDocument()
}
