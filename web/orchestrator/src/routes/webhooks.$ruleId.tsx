import { Link, createFileRoute, useNavigate } from '@tanstack/react-router'
import { WebhookRuleForm } from '../components/organisms/WebhookRuleForm'
import { PageLayout } from '../components/templates/PageLayout'
import { deleteWebhookRule, saveWebhookRule } from '../webhooks/api'
import { useWebhookRule } from '../webhooks/useWebhookRule'

const BackLink = () => (
  <p className="text-sm">
    <Link to="/webhooks" className="text-muted hover:text-fg">
      ← Webhooks
    </Link>
  </p>
)

const WebhookRulePage = () => {
  const { ruleId } = Route.useParams()
  const rule = useWebhookRule(ruleId)
  const navigate = useNavigate()

  if (rule.state.status === 'loading') {
    return (
      <PageLayout title="Webhook rule" subtitle="Loading…" current="webhooks">
        <BackLink />
        <p className="text-sm text-muted">Loading webhook rule…</p>
      </PageLayout>
    )
  }

  if (rule.state.status === 'error') {
    return (
      <PageLayout title="Webhook rule" subtitle="Could not load" current="webhooks">
        <BackLink />
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">
          {rule.state.message}
        </p>
      </PageLayout>
    )
  }

  const detail = rule.state.value

  return (
    <PageLayout
      title={detail.event}
      subtitle="Edit the match, target workflow, static inputs, and payload field."
      current="webhooks"
    >
      <BackLink />
      <WebhookRuleForm
        initial={{
          event: detail.event,
          owner: detail.owner ?? '',
          repo: detail.repo ?? '',
          targetKind: detail.targetKind,
          workflowId: detail.workflowId,
          data: detail.data,
          payloadField: detail.payloadField,
          actions: detail.actions,
        }}
        submitLabel="Save rule"
        onCancel={() => {
          void navigate({ to: '/webhooks' })
        }}
        onSubmit={async (draft) => {
          await saveWebhookRule(detail.id, draft)
          rule.reload()
        }}
      />
      <button
        type="button"
        onClick={async () => {
          await deleteWebhookRule(detail.id)
          await navigate({ to: '/webhooks' })
        }}
        className="self-start border border-line px-4 py-2 text-xs tracking-[0.16em] text-muted uppercase"
      >
        Delete rule
      </button>
    </PageLayout>
  )
}

export const Route = createFileRoute('/webhooks/$ruleId')({
  component: WebhookRulePage,
})
