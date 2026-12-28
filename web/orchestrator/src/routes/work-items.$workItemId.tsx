import { useState } from 'react'
import { Link, createFileRoute } from '@tanstack/react-router'
import { ConfirmDialog } from '../components/molecules/ConfirmDialog'
import { DelegateExecutionViewer } from '../components/organisms/DelegateExecutionViewer'
import { RunList } from '../components/organisms/RunList'
import { WorkItemDetail } from '../components/organisms/WorkItemDetail'
import { WorkflowExecutionViewer } from '../components/organisms/WorkflowExecutionViewer'
import { PageLayout } from '../components/templates/PageLayout'
import { useTrackedWorkItemDetail } from '../workItems/useTrackedWorkItemDetail'

type PendingAction = 'cancel' | 'release'

const WorkItemDetailPage = () => {
  const { workItemId } = Route.useParams()
  const detail = useTrackedWorkItemDetail(workItemId)
  const [pendingAction, setPendingAction] = useState<PendingAction | null>(null)
  const detailCard =
    detail.kind === 'ready' ? (
      <WorkItemDetail
        item={detail.item}
        attachedWorkflow={detail.attachedWorkflow}
        workflowSnapshot={detail.workflowSnapshot}
        actionPending={detail.actionPending}
        actionError={detail.actionError}
        onCancel={() => setPendingAction('cancel')}
        onRelease={() => setPendingAction('release')}
      />
    ) : null

  return (
    <PageLayout
      title="Tracked work item"
      subtitle="Lifecycle status, runs, and operator actions."
      current="work-items"
      wide
      fit={
        detail.kind === 'ready' &&
        (detail.delegateExecution !== null || detail.workflowGraph !== null)
      }
    >
      <p className="text-sm">
        <Link to="/work-items" search={{ tab: 'board' }} className="text-muted hover:text-fg">
          ← Work items
        </Link>
      </p>
      {detail.kind === 'loading' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">
          Loading work item…
        </p>
      ) : null}
      {detail.kind === 'error' ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">{detail.message}</p>
      ) : null}
      {detail.kind === 'ready' ? (
        <>
          {detail.delegateExecution !== null ? (
            <DelegateExecutionViewer
              rootWorkItemId={detail.item.id}
              rootWorkItemData={detail.rootWorkItemData}
              status={detail.item.status}
              snapshot={detail.delegateExecution.snapshot}
              state={detail.delegateExecution.state}
              output={detail.delegateExecution.output}
              leading={detailCard}
            />
          ) : detail.workflowGraph !== null ? (
            <WorkflowExecutionViewer
              rootWorkItemId={detail.item.id}
              rootWorkItemData={detail.rootWorkItemData}
              snapshot={detail.workflowGraph}
              nodeExecutions={detail.nodeExecutions}
              error={detail.nodeExecutionsError}
              onRetry={() => {
                void detail.retryNodeExecutions()
              }}
              leading={detailCard}
            />
          ) : (
            <>
              {detailCard}
              <RunList runs={detail.runs} />
            </>
          )}
          {pendingAction === 'cancel' ? (
            <ConfirmDialog
              title="Cancel work item"
              message="Cancel this tracked work item?"
              confirmLabel="Cancel work item"
              cancelLabel="Keep"
              danger
              busy={detail.actionPending}
              onConfirm={() => {
                setPendingAction(null)
                void detail.cancel()
              }}
              onCancel={() => setPendingAction(null)}
            />
          ) : null}
          {pendingAction === 'release' ? (
            <ConfirmDialog
              title="Release work item"
              message="Release this tracked work item back to pending?"
              confirmLabel="Release"
              cancelLabel="Keep"
              danger
              busy={detail.actionPending}
              onConfirm={() => {
                setPendingAction(null)
                void detail.release()
              }}
              onCancel={() => setPendingAction(null)}
            />
          ) : null}
        </>
      ) : null}
    </PageLayout>
  )
}

export const Route = createFileRoute('/work-items/$workItemId')({
  component: WorkItemDetailPage,
})
