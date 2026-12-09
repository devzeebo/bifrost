import { useState } from 'react'
import { createFileRoute } from '@tanstack/react-router'
import { ProjectsSectionNav } from '../components/molecules/ProjectsSectionNav'
import { RepositoryForm } from '../components/organisms/RepositoryForm'
import { RepositoryLibrary } from '../components/organisms/RepositoryLibrary'
import { PageLayout } from '../components/templates/PageLayout'
import { registerRepository, removeRepository, updateRepository } from '../projects/api'
import { useRepositoryLibrary } from '../projects/useRepositoryLibrary'

const RepositoriesPage = () => {
  const { state, reload } = useRepositoryLibrary()
  const [registering, setRegistering] = useState(false)
  const [actionError, setActionError] = useState<string | null>(null)

  return (
    <PageLayout
      title="Repositories"
      subtitle="Git repositories registered once and linked to projects or used as workflow sources."
      current="projects"
      actions={
        <button
          type="button"
          onClick={() => setRegistering((current) => !current)}
          className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase"
        >
          Register repository
        </button>
      }
    >
      <ProjectsSectionNav active="repositories" />
      {registering ? (
        <RepositoryForm
          submitLabel="Register"
          busyLabel="Registering…"
          onCancel={() => setRegistering(false)}
          onSubmit={async (input) => {
            await registerRepository(crypto.randomUUID(), input)
            setRegistering(false)
            reload()
          }}
        />
      ) : null}
      {state.status === 'loading' ? (
        <p className="text-sm text-muted">Loading repositories…</p>
      ) : null}
      {state.status === 'error' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">{state.message}</p>
      ) : null}
      {state.status === 'ready' ? (
        <div className="flex flex-col gap-3">
          {actionError ? <p className="text-sm text-signal">{actionError}</p> : null}
          <RepositoryLibrary
            items={state.value}
            onUpdate={async (id, input) => {
              await updateRepository(id, input)
              reload()
            }}
            onRemove={(id) => {
              setActionError(null)
              void removeRepository(id).then(reload, (error: unknown) => {
                setActionError(error instanceof Error ? error.message : 'Could not remove repository')
              })
            }}
          />
        </div>
      ) : null}
    </PageLayout>
  )
}

export const Route = createFileRoute('/projects/repositories')({
  component: RepositoriesPage,
})
