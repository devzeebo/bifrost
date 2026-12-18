import { useState } from 'react'
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router'
import { RegisterWorkflowForm } from '../components/organisms/RegisterWorkflowForm'
import { WorkflowLibrary } from '../components/organisms/WorkflowLibrary'
import { PageLayout } from '../components/templates/PageLayout'
import { delegateWorkflowApi } from '../delegateWorkflows/api'
import { useWorkflowLibrary } from '../workflows/useWorkflowLibrary'

const DelegateWorkflowLibraryPage = () => {
  const library = useWorkflowLibrary(delegateWorkflowApi)
  const navigate = useNavigate()
  const [registering, setRegistering] = useState(false)

  return (
    <PageLayout
      title="Delegate workflows"
      subtitle="Graphs of whole workflows: each step runs a workflow, and a model picks the next branch."
      current="delegate-workflows"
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
            to="/delegate-workflows/new"
            className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase"
          >
            New delegate workflow
          </Link>
        </div>
      }
    >
      {registering ? (
        <RegisterWorkflowForm
          api={delegateWorkflowApi}
          definitionFile="delegate-workflow.yaml"
          onCancel={() => setRegistering(false)}
          onRegistered={(delegateWorkflowId) => {
            void navigate({
              to: '/delegate-workflows/$delegateWorkflowId',
              params: { delegateWorkflowId },
            })
          }}
        />
      ) : null}
      {library.status === 'loading' ? (
        <p className="text-sm text-muted">Loading delegate workflows…</p>
      ) : null}
      {library.status === 'error' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">{library.message}</p>
      ) : null}
      {library.status === 'ready' ? (
        <div className="flex flex-col gap-3">
          {library.deleteError ? <p className="text-sm text-signal">{library.deleteError}</p> : null}
          <WorkflowLibrary
            kind="delegate-workflow"
            items={library.items}
            onDelete={(id) => void library.deleteWorkflow(id)}
          />
        </div>
      ) : null}
    </PageLayout>
  )
}

export const Route = createFileRoute('/delegate-workflows/')({
  component: DelegateWorkflowLibraryPage,
})
