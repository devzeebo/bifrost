import { Link, createFileRoute, useNavigate } from '@tanstack/react-router'
import { SecretDetailsPanel } from '../components/organisms/SecretDetailsPanel'
import { PageLayout } from '../components/templates/PageLayout'
import { deleteSecret, renameSecret, setSecretValue } from '../secrets/api'
import { useSecret } from '../secrets/useSecret'

const BackLink = () => (
  <p className="text-sm">
    <Link to="/secrets" className="text-muted hover:text-fg">
      ← Secrets
    </Link>
  </p>
)

const SecretPage = () => {
  const { secretId } = Route.useParams()
  const secret = useSecret(secretId)
  const navigate = useNavigate()

  if (secret.state.status === 'loading') {
    return (
      <PageLayout title="Secret" subtitle="Loading…" current="secrets">
        <BackLink />
        <p className="text-sm text-muted">Loading secret…</p>
      </PageLayout>
    )
  }

  if (secret.state.status === 'error') {
    return (
      <PageLayout title="Secret" subtitle="Could not load" current="secrets">
        <BackLink />
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">
          {secret.state.message}
        </p>
      </PageLayout>
    )
  }

  const detail = secret.state.value
  const afterChange = async (action: () => Promise<void>) => {
    await action()
    secret.reload()
  }

  return (
    <PageLayout title={detail.name} subtitle="Secret metadata. The stored value is never displayed." current="secrets">
      <BackLink />
      <SecretDetailsPanel
        secret={detail}
        onRename={(name) => afterChange(() => renameSecret(detail.id, name))}
        onReplaceValue={(value) => afterChange(() => setSecretValue(detail.id, value))}
        onDelete={async () => {
          await deleteSecret(detail.id)
          await navigate({ to: '/secrets' })
        }}
      />
    </PageLayout>
  )
}

export const Route = createFileRoute('/secrets/$secretId')({
  component: SecretPage,
})
