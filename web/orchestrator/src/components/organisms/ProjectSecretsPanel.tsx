import { useState } from 'react'
import type { ProjectSummary } from '../../projects/types'
import { createSecret } from '../../secrets/api'
import { useSecretLibrary } from '../../secrets/useSecretLibrary'
import { CreateSecretForm } from './CreateSecretForm'
import { SecretLibrary } from './SecretLibrary'

type ProjectSecretsPanelProps = {
  readonly project: ProjectSummary | { readonly id: string; readonly name: string; readonly isArchived: boolean }
}

export const ProjectSecretsPanel = ({ project }: ProjectSecretsPanelProps) => {
  const library = useSecretLibrary(project.id)
  const [creating, setCreating] = useState(false)

  return (
    <section className="flex flex-col gap-4">
      <div className="flex items-end justify-between gap-4">
        <div>
          <h2 className="text-lg text-fg">Project secrets</h2>
          <p className="text-sm text-muted">
            These names override global secrets when a script passes this project id to withSecret.
          </p>
        </div>
        {project.isArchived ? null : (
          <button
            type="button"
            onClick={() => setCreating((current) => !current)}
            className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase"
          >
            New secret
          </button>
        )}
      </div>
      {creating ? (
        <CreateSecretForm
          projects={[{ id: project.id, name: project.name, description: '', isArchived: project.isArchived, repositoryCount: 0 }]}
          defaultProjectId={project.id}
          onCancel={() => setCreating(false)}
          onSubmit={async ({ name, value, projectId }) => {
            await createSecret({
              id: crypto.randomUUID(),
              name,
              value,
              projectId: projectId ?? project.id,
            })
            setCreating(false)
            library.reload()
          }}
        />
      ) : null}
      {library.state.status === 'loading' ? (
        <p className="text-sm text-muted">Loading secrets…</p>
      ) : null}
      {library.state.status === 'error' ? (
        <p className="text-sm text-signal">{library.state.message}</p>
      ) : null}
      {library.state.status === 'ready' ? (
        <SecretLibrary
          items={library.state.value}
          emptyLabel="No project secrets yet. A matching global secret is used when this project has no override."
        />
      ) : null}
    </section>
  )
}
