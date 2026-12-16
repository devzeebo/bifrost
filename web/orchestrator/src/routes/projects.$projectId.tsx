import { Link, createFileRoute } from '@tanstack/react-router'
import { ProjectDetailsPanel } from '../components/organisms/ProjectDetailsPanel'
import { ProjectRepositoriesPanel } from '../components/organisms/ProjectRepositoriesPanel'
import { ProjectSecretsPanel } from '../components/organisms/ProjectSecretsPanel'
import { PageLayout } from '../components/templates/PageLayout'
import {
  archiveProject,
  changeProjectDescription,
  linkRepository,
  renameProject,
  restoreProject,
  unlinkRepository,
} from '../projects/api'
import { useProject } from '../projects/useProject'
import { useRepositoryLibrary } from '../projects/useRepositoryLibrary'

const BackLink = () => (
  <p className="text-sm">
    <Link to="/projects" className="text-muted hover:text-fg">
      ← Projects
    </Link>
  </p>
)

const ProjectPage = () => {
  const { projectId } = Route.useParams()
  const project = useProject(projectId)
  const repositories = useRepositoryLibrary()

  if (project.state.status === 'loading') {
    return (
      <PageLayout title="Project" subtitle="Loading…" current="projects">
        <BackLink />
        <p className="text-sm text-muted">Loading project…</p>
      </PageLayout>
    )
  }

  if (project.state.status === 'error') {
    return (
      <PageLayout title="Project" subtitle="Could not load" current="projects">
        <BackLink />
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">
          {project.state.message}
        </p>
      </PageLayout>
    )
  }

  const detail = project.state.value
  const afterChange = async (action: () => Promise<void>) => {
    await action()
    project.reload()
  }

  return (
    <PageLayout
      title={detail.name}
      subtitle={detail.isArchived ? 'Archived project' : 'Project details and linked repositories.'}
      current="projects"
    >
      <BackLink />
      <ProjectDetailsPanel
        project={detail}
        onRename={(name) => afterChange(() => renameProject(detail.id, name))}
        onChangeDescription={(description) =>
          afterChange(() => changeProjectDescription(detail.id, description))
        }
        onArchive={() => afterChange(() => archiveProject(detail.id))}
        onRestore={() => afterChange(() => restoreProject(detail.id))}
      />
      {repositories.state.status === 'error' ? (
        <p className="text-sm text-signal">{repositories.state.message}</p>
      ) : null}
      <ProjectRepositoriesPanel
        repositories={repositories.state.status === 'ready' ? repositories.state.value : []}
        linkedIds={detail.repositoryIds}
        readOnly={detail.isArchived}
        onLink={(repositoryId) => afterChange(() => linkRepository(detail.id, repositoryId))}
        onUnlink={(repositoryId) => afterChange(() => unlinkRepository(detail.id, repositoryId))}
      />
      <ProjectSecretsPanel project={detail} />
    </PageLayout>
  )
}

export const Route = createFileRoute('/projects/$projectId')({
  component: ProjectPage,
})
