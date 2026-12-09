import { listRepositories } from './api'
import type { RepositorySummary } from './types'
import { useLoaded } from './useLoaded'

export const useRepositoryLibrary = () =>
  useLoaded<readonly RepositorySummary[]>(
    listRepositories,
    'repositories',
    'Could not load repositories',
  )
