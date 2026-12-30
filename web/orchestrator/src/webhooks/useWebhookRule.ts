import { getWebhookRule } from './api'
import type { WebhookRule } from './types'
import { useLoaded } from '../projects/useLoaded'

export const useWebhookRule = (id: string) =>
  useLoaded<WebhookRule>(() => getWebhookRule(id), id, 'Could not load webhook rule')
