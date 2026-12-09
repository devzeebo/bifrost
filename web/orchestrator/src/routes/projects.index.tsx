import { useState } from 'react'
import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { ProjectsSectionNav } from '../components/molecules/ProjectsSectionNav'
import { CreateProjectForm } from '../components/organisms/CreateProjectForm'
import { ProjectLibrary } from '../components/organisms/ProjectLibrary'
import { PageLayout } from '../components/templates/PageLayout'
import { archiveProject, createProject, restoreProject } from '../projects/api'
import { useProjectLibrary } from '../projects/useProjectLibrary'

const ProjectLibraryPage = () => {
  const [includeArchived, setIncludeArchived] = useState(false)
  const [creating, setCreating] = useState(false)
  const [actionError, setActionError] = useState<string | null>(null)
  const { state, reload } = useProjectLibrary(includeArchived)
  const navigate = useNavigate()

  const change = async (action: () => Promise<void>) => {
    setActionError(null)
    try {
      await action()
      reload()
    } catch (error) {
      setActionError(error instanceof Error ? error.message : 'Could not update project')
    }
  }

  return (
    <PageLayout
      title="Projects"
      subtitle="Projects group the repositories a team works in."
      current="projects"
      actions={
        <button
          type="button"
          onClick={() => setCreating((current) => !current)}
          className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase"
        >
          New project
        </button>
      }
    >
      <ProjectsSectionNav active="projects" />
      {creating ? (
        <CreateProjectForm
          onCancel={() => setCreating(false)}
          onSubmit={async ({ name, description }) => {
            const id = crypto.randomUUID()
            await createProject({ id, name, description })
            await navigate({ to: '/projects/$projectId', params: { projectId: id } })
          }}
        />
      ) : null}
      <label className="flex items-center gap-2 text-sm text-muted">
        <input
          type="checkbox"
          checked={includeArchived}
          onChange={(event) => setIncludeArchived(event.target.checked)}
        />
        Show archived
      </label>
      {state.status === 'loading' ? <p className="text-sm text-muted">Loading projects…</p> : null}
      {state.status === 'error' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">{state.message}</p>
      ) : null}
      {state.status === 'ready' ? (
        <div className="flex flex-col gap-3">
          {actionError ? <p className="text-sm text-signal">{actionError}</p> : null}
          <ProjectLibrary
            items={state.value}
            onArchive={(id) => void change(() => archiveProject(id))}
            onRestore={(id) => void change(() => restoreProject(id))}
          />
        </div>
      ) : null}
    </PageLayout>
  )
}

export const Route = createFileRoute('/projects/')({
  component: ProjectLibraryPage,
})
