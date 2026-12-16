import { listSecrets } from './api'
import type { SecretSummary } from './types'
import { useLoaded } from '../projects/useLoaded'

export const useSecretLibrary = (projectId?: string) =>
  useLoaded<readonly SecretSummary[]>(
    () => listSecrets(projectId === undefined ? {} : { projectId }),
    projectId ?? 'global',
    'Could not load secrets',
  )
