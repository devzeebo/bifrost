export type ProjectSummary = {
  readonly id: string
  readonly name: string
  readonly description: string
  readonly isArchived: boolean
  readonly repositoryCount: number
}

export type ProjectDetail = {
  readonly id: string
  readonly name: string
  readonly description: string
  readonly isArchived: boolean
  readonly repositoryIds: readonly string[]
}

export type RepositorySummary = {
  readonly id: string
  readonly name: string
  readonly url: string
  readonly defaultBranch: string
}

export type RepositoryDetail = RepositorySummary & {
  readonly projectIds: readonly string[]
}

export type RepositoryInput = {
  readonly name: string
  readonly url: string
  readonly defaultBranch: string
}
