import { useState } from 'react'
import { Link, createFileRoute } from '@tanstack/react-router'
import { CanceledWorkItems } from '../components/organisms/CanceledWorkItems'
import { CreateWorkflowWorkItemForm } from '../components/organisms/CreateWorkflowWorkItemForm'
import { WorkItemsBoard } from '../components/organisms/WorkItemsBoard'
import { PageLayout } from '../components/templates/PageLayout'
import { useWorkItemsBoard } from '../workItems/useWorkItemsBoard'

type WorkItemsSearch = {
  readonly tab: 'board' | 'canceled'
}

const WorkItemsPage = () => {
  const { tab } = Route.useSearch()
  const navigate = Route.useNavigate()
  const board = useWorkItemsBoard()
  const [formOpen, setFormOpen] = useState(false)
  const [submittedId, setSubmittedId] = useState<string | null>(null)

  return (
    <PageLayout
      title="Work items"
      subtitle="Tracked work across the cluster. Refreshes every 2 seconds."
      current="work-items"
      actions={
        <button
          type="button"
          onClick={() => {
            setSubmittedId(null)
            setFormOpen((open) => !open)
          }}
          className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase"
        >
          {formOpen ? 'Close form' : 'Create workflow work item'}
        </button>
      }
    >
      <nav className="flex flex-wrap gap-4 text-sm">
        <button
          type="button"
          onClick={() => {
            void navigate({ search: { tab: 'board' } })
          }}
          className={tab === 'board' ? 'text-signal' : 'text-muted hover:text-fg'}
        >
          Board
        </button>
        <button
          type="button"
          onClick={() => {
            void navigate({ search: { tab: 'canceled' } })
          }}
          className={tab === 'canceled' ? 'text-signal' : 'text-muted hover:text-fg'}
        >
          Canceled
        </button>
      </nav>
      {formOpen ? (
        <CreateWorkflowWorkItemForm
          onCancel={() => setFormOpen(false)}
          onSubmitted={(workItemId) => {
            setSubmittedId(workItemId)
            setFormOpen(false)
          }}
        />
      ) : null}
      {submittedId !== null ? (
        <p className="text-sm text-muted">
          Submitted{' '}
          <Link
            to="/work-items/$workItemId"
            params={{ workItemId: submittedId }}
            className="text-fg hover:text-signal"
          >
            {submittedId.slice(0, 8)}
          </Link>
          . It should appear on the board shortly.
        </p>
      ) : null}
      {tab === 'board' ? (
        <WorkItemsBoard
          pending={board.pending}
          paused={board.paused}
          inProgress={board.inProgress}
          done={board.done}
          failed={board.failed}
          onHideDone={board.hideDone}
          onDismissFailed={board.dismissFailed}
        />
      ) : (
        <CanceledWorkItems items={board.canceled} />
      )}
    </PageLayout>
  )
}

export const Route = createFileRoute('/work-items/')({
  validateSearch: (search: Record<string, unknown>): WorkItemsSearch => ({
    tab: search.tab === 'canceled' ? 'canceled' : 'board',
  }),
  component: WorkItemsPage,
})
