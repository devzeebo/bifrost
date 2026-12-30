import { listWebhookRules } from './api'
import type { WebhookRule } from './types'
import { useLoaded } from '../projects/useLoaded'

export const useWebhookRuleLibrary = () =>
  useLoaded<readonly WebhookRule[]>(() => listWebhookRules(), 'all', 'Could not load webhook rules')
