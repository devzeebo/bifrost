import { Link } from '@tanstack/react-router'
import { ruleFilterLabel } from '../../webhooks/api'
import type { WebhookRule } from '../../webhooks/types'

type WebhookRuleLibraryProps = {
  readonly items: readonly WebhookRule[]
}

export const WebhookRuleLibrary = ({ items }: WebhookRuleLibraryProps) => {
  if (items.length === 0) {
    return (
      <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">
        No webhook rules yet. Create one to start a workflow from a GitHub delivery.
      </p>
    )
  }

  return (
    <ul className="flex flex-col border border-line">
      {items.map((item) => (
        <li
          key={item.id}
          className="flex items-center justify-between gap-4 border-b border-line px-5 py-4 last:border-b-0 hover:bg-surface"
        >
          <Link
            to="/webhooks/$ruleId"
            params={{ ruleId: item.id }}
            className="flex min-w-0 flex-1 items-center justify-between gap-4"
          >
            <span className="text-fg">{item.event}</span>
            <span className="text-xs text-muted">
              {ruleFilterLabel(item)} · {item.targetKind} · {item.payloadField}
            </span>
          </Link>
        </li>
      ))}
    </ul>
  )
}
