import { Link, createFileRoute, useNavigate } from '@tanstack/react-router'
import { WebhookRuleForm } from '../components/organisms/WebhookRuleForm'
import { PageLayout } from '../components/templates/PageLayout'
import { createWebhookRule } from '../webhooks/api'

const NewWebhookRulePage = () => {
  const navigate = useNavigate()

  return (
    <PageLayout
      title="New webhook rule"
      subtitle="A matching verified delivery starts the selected workflow with the payload on the named field."
      current="webhooks"
    >
      <p className="text-sm">
        <Link to="/webhooks" className="text-muted hover:text-fg">
          ← Webhooks
        </Link>
      </p>
      <WebhookRuleForm
        submitLabel="Create rule"
        onCancel={() => {
          void navigate({ to: '/webhooks' })
        }}
        onSubmit={async (draft) => {
          const id = crypto.randomUUID()
          await createWebhookRule(id, draft)
          await navigate({ to: '/webhooks/$ruleId', params: { ruleId: id } })
        }}
      />
    </PageLayout>
  )
}

export const Route = createFileRoute('/webhooks/new')({
  component: NewWebhookRulePage,
})
