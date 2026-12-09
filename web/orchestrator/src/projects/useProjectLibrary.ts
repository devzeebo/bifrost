import { listProjects } from './api'
import type { ProjectSummary } from './types'
import { useLoaded } from './useLoaded'

export const useProjectLibrary = (includeArchived: boolean) =>
  useLoaded<readonly ProjectSummary[]>(
    () => listProjects({ includeArchived }),
    `archived:${includeArchived}`,
    'Could not load projects',
  )
