import { useState } from 'react'
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router'
import { RegisterWorkflowForm } from '../components/organisms/RegisterWorkflowForm'
import { WorkflowLibrary } from '../components/organisms/WorkflowLibrary'
import { PageLayout } from '../components/templates/PageLayout'
import { useWorkflowLibrary } from '../workflows/useWorkflowLibrary'

const WorkflowLibraryPage = () => {
  const library = useWorkflowLibrary()
  const navigate = useNavigate()
  const [registering, setRegistering] = useState(false)

  return (
    <PageLayout
      title="Workflows"
      subtitle="Workflow definitions stored in git: edit, version, and publish."
      current="workflows"
      actions={
        <div className="flex gap-2">
          <button
            type="button"
            onClick={() => setRegistering((current) => !current)}
            className="border border-line px-4 py-2 text-xs tracking-[0.16em] text-fg uppercase"
          >
            Add from repository
          </button>
          <Link
            to="/workflows/new"
            className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase"
          >
            New workflow
          </Link>
        </div>
      }
    >
      {registering ? (
        <RegisterWorkflowForm
          onCancel={() => setRegistering(false)}
          onRegistered={(workflowId) => {
            void navigate({ to: '/workflows/$workflowId', params: { workflowId } })
          }}
        />
      ) : null}
      {library.status === 'loading' ? (
        <p className="text-sm text-muted">Loading workflows…</p>
      ) : null}
      {library.status === 'error' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">{library.message}</p>
      ) : null}
      {library.status === 'ready' ? (
        <div className="flex flex-col gap-3">
          {library.deleteError ? (
            <p className="text-sm text-signal">{library.deleteError}</p>
          ) : null}
          <WorkflowLibrary items={library.items} onDelete={(id) => void library.deleteWorkflow(id)} />
        </div>
      ) : null}
    </PageLayout>
  )
}

export const Route = createFileRoute('/workflows/')({
  component: WorkflowLibraryPage,
})
