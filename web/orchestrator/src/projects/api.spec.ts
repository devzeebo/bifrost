import { describe, expect } from 'vitest'
import test from 'vitest-gwt'
import {
  parseProjectDetail,
  parseProjectList,
  parseRepositoryDetail,
  parseRepositoryList,
} from './api'

describe('projects api parsers', () => {
  test('parses a project list', {
    given: {
      a_project_list_payload,
    },
    when: {
      the_project_list_is_parsed,
    },
    then: {
      the_projects_are_returned,
    },
  })

  test('rejects a malformed project list', {
    given: {
      a_malformed_project_list_payload,
    },
    when: {
      the_project_list_is_parsed_expecting_failure,
    },
    then: {
      parsing_failed,
    },
  })

  test('parses a project detail with linked repositories', {
    given: {
      a_project_detail_payload,
    },
    when: {
      the_project_detail_is_parsed,
    },
    then: {
      the_linked_repository_ids_are_returned,
    },
  })

  test('parses repositories and their linked projects', {
    given: {
      a_repository_payload,
    },
    when: {
      the_repository_is_parsed,
    },
    then: {
      the_repository_has_its_project_ids,
    },
  })

  test('defaults the branch when the repository omits it', {
    given: {
      a_repository_list_without_branch,
    },
    when: {
      the_repository_list_is_parsed,
    },
    then: {
      the_branch_defaults_to_main,
    },
  })
})

type Context = {
  payload: unknown
  projects: ReturnType<typeof parseProjectList>
  project: ReturnType<typeof parseProjectDetail>
  repository: ReturnType<typeof parseRepositoryDetail>
  repositories: ReturnType<typeof parseRepositoryList>
  error: unknown
}

function a_project_list_payload(this: Context) {
  this.payload = {
    items: [
      { id: 'p1', name: 'Bifrost', description: 'platform', isArchived: false, repositoryCount: 2 },
      { id: 'p2', name: 'Old', isArchived: true },
    ],
  }
}

function a_malformed_project_list_payload(this: Context) {
  this.payload = { items: [{ id: 5 }] }
}

function a_project_detail_payload(this: Context) {
  this.payload = {
    id: 'p1',
    name: 'Bifrost',
    description: 'platform',
    isArchived: false,
    repositoryIds: ['r1', 'r2'],
  }
}

function a_repository_payload(this: Context) {
  this.payload = {
    id: 'r1',
    name: 'Server',
    url: 'https://git.example.com/server.git',
    defaultBranch: 'trunk',
    projectIds: ['p1'],
  }
}

function a_repository_list_without_branch(this: Context) {
  this.payload = { items: [{ id: 'r1', name: 'Server', url: 'https://git.example.com/s.git' }] }
}

function the_project_list_is_parsed(this: Context) {
  this.projects = parseProjectList(this.payload)
}

function the_project_list_is_parsed_expecting_failure(this: Context) {
  try {
    parseProjectList(this.payload)
  } catch (error) {
    this.error = error
  }
}

function the_project_detail_is_parsed(this: Context) {
  this.project = parseProjectDetail(this.payload)
}

function the_repository_is_parsed(this: Context) {
  this.repository = parseRepositoryDetail(this.payload)
}

function the_repository_list_is_parsed(this: Context) {
  this.repositories = parseRepositoryList(this.payload)
}

function the_projects_are_returned(this: Context) {
  expect(this.projects).toEqual([
    { id: 'p1', name: 'Bifrost', description: 'platform', isArchived: false, repositoryCount: 2 },
    { id: 'p2', name: 'Old', description: '', isArchived: true, repositoryCount: 0 },
  ])
}

function parsing_failed(this: Context) {
  expect(this.error).toBeInstanceOf(Error)
}

function the_linked_repository_ids_are_returned(this: Context) {
  expect(this.project.repositoryIds).toEqual(['r1', 'r2'])
}

function the_repository_has_its_project_ids(this: Context) {
  expect(this.repository).toEqual({
    id: 'r1',
    name: 'Server',
    url: 'https://git.example.com/server.git',
    defaultBranch: 'trunk',
    projectIds: ['p1'],
  })
}

function the_branch_defaults_to_main(this: Context) {
  expect(this.repositories[0]?.defaultBranch).toBe('main')
}
