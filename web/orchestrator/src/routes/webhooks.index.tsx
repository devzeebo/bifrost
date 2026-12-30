import { Link, createFileRoute } from '@tanstack/react-router'
import { WebhookRuleLibrary } from '../components/organisms/WebhookRuleLibrary'
import { PageLayout } from '../components/templates/PageLayout'
import { useWebhookRuleLibrary } from '../webhooks/useWebhookRuleLibrary'

const WebhooksPage = () => {
  const rules = useWebhookRuleLibrary()

  return (
    <PageLayout
      title="Webhooks"
      subtitle="Matching GitHub deliveries start an attached workflow run. Point the repository hook at POST /hooks/github on port 8087."
      current="webhooks"
      actions={
        <Link
          to="/webhooks/new"
          className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase"
        >
          New rule
        </Link>
      }
    >
      <p className="border border-line bg-surface px-5 py-4 text-sm text-muted">
        Hook URL: <span className="text-fg">POST http://127.0.0.1:8087/hooks/github</span>
      </p>
      {rules.state.status === 'loading' ? (
        <p className="text-sm text-muted">Loading webhook rules…</p>
      ) : null}
      {rules.state.status === 'error' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">
          {rules.state.message}
        </p>
      ) : null}
      {rules.state.status === 'ready' ? <WebhookRuleLibrary items={rules.state.value} /> : null}
    </PageLayout>
  )
}

export const Route = createFileRoute('/webhooks/')({
  component: WebhooksPage,
})
