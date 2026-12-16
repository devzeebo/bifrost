import { getSecret } from './api'
import type { SecretDetail } from './types'
import { useLoaded } from '../projects/useLoaded'

export const useSecret = (id: string) =>
  useLoaded<SecretDetail>(() => getSecret(id), id, 'Could not load secret')
