import { useState } from 'react'
import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { CreateSecretForm } from '../components/organisms/CreateSecretForm'
import { SecretLibrary } from '../components/organisms/SecretLibrary'
import { PageLayout } from '../components/templates/PageLayout'
import { useProjectLibrary } from '../projects/useProjectLibrary'
import { createSecret } from '../secrets/api'
import { useSecretLibrary } from '../secrets/useSecretLibrary'

const SecretsPage = () => {
  const [creating, setCreating] = useState(false)
  const secrets = useSecretLibrary()
  const projects = useProjectLibrary(false)
  const navigate = useNavigate()

  return (
    <PageLayout
      title="Secrets"
      subtitle="Named credentials for node scripts. Values are stored encrypted and never shown again."
      current="secrets"
      actions={
        <button
          type="button"
          onClick={() => setCreating((current) => !current)}
          className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase"
        >
          New secret
        </button>
      }
    >
      {creating ? (
        <CreateSecretForm
          projects={projects.state.status === 'ready' ? projects.state.value : []}
          onCancel={() => setCreating(false)}
          onSubmit={async ({ name, value, projectId }) => {
            const id = crypto.randomUUID()
            await createSecret({ id, name, value, projectId })
            await navigate({ to: '/secrets/$secretId', params: { secretId: id } })
          }}
        />
      ) : null}
      {secrets.state.status === 'loading' ? (
        <p className="text-sm text-muted">Loading secrets…</p>
      ) : null}
      {secrets.state.status === 'error' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">
          {secrets.state.message}
        </p>
      ) : null}
      {secrets.state.status === 'ready' ? <SecretLibrary items={secrets.state.value} /> : null}
    </PageLayout>
  )
}

export const Route = createFileRoute('/secrets/')({
  component: SecretsPage,
})
