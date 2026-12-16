export type SecretSummary = {
  readonly id: string
  readonly name: string
  readonly projectId: string | null
  readonly createdAt: string
  readonly updatedAt: string
}

export type SecretDetail = SecretSummary
