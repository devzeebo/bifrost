import { getProject } from './api'
import type { ProjectDetail } from './types'
import { useLoaded } from './useLoaded'

export const useProject = (id: string) =>
  useLoaded<ProjectDetail>(() => getProject(id), id, 'Could not load project')
