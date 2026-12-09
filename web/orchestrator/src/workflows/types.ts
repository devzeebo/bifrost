export type NodePosition = {
  readonly x: number
  readonly y: number
}

export type WorkflowPort = {
  readonly id: string
  readonly name: string
  /** TypeScript type expression (source of truth). */
  readonly schema: string
}

export type NodeDefinition = {
  readonly style: string | null
  readonly spec: unknown
}

export type WorkflowNode = {
  readonly id: string
  readonly name: string
  readonly position: NodePosition
  readonly inputs: readonly WorkflowPort[]
  readonly outputs: readonly WorkflowPort[]
  readonly definition: NodeDefinition | null
}

export type WorkflowConnection = {
  readonly id: string
  readonly outputPortId: string
  readonly inputPortId: string
}

export type WorkflowDrawing = {
  readonly id: string
  readonly name: string
  readonly nodes: readonly WorkflowNode[]
  readonly connections: readonly WorkflowConnection[]
}

/** Where a workflow lives in git: repository | subpath | ref (branch or tag). */
export type WorkflowSource = {
  readonly repository: string
  /** The registered repository (Projects) this source was resolved from, or null for a free-form URL. */
  readonly repositoryId: string | null
  readonly subpath: string
  readonly ref: string
}

/**
 * A source as submitted: either a free-form `repository` URL or the id of a registered repository.
 * With a `repositoryId` the server fills in the URL and, when `ref` is omitted, the default branch.
 */
export type WorkflowSourceInput = {
  readonly repositoryId?: string
  readonly repository?: string
  readonly subpath: string
  readonly ref?: string
}

export type WorkflowDetail = WorkflowDrawing & {
  /** Per-workflow version number; each version is a commit on the source ref. */
  readonly version: number
  readonly commitSha: string | null
  readonly isPublished: boolean
  readonly source: WorkflowSource
}

export type WorkflowSummary = {
  readonly id: string
  readonly name: string
  readonly source: WorkflowSource
  readonly headVersion: number | null
  readonly publishedVersion: number | null
  readonly hasUnpublishedChanges: boolean
}

export type WorkflowVersion = {
  readonly versionId: string
  readonly version: number
  readonly commitSha: string
  readonly name: string
  readonly message: string
  readonly author: string
  readonly committedAt: string
  readonly isPublished: boolean
  readonly isHead: boolean
}

export type WorkflowVersionList = {
  readonly source: WorkflowSource
  /** Newest first. */
  readonly items: readonly WorkflowVersion[]
}

export type SaveRefusalHighlight = {
  readonly connectionIds: readonly string[]
  readonly nodeIds: readonly string[]
  readonly message: string
}
