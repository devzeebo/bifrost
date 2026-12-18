import { Link, createFileRoute } from '@tanstack/react-router'
import { DelegateWorkflowEditor } from '../components/organisms/DelegateWorkflowEditor'
import { WorkflowVersionPanel } from '../components/organisms/WorkflowVersionPanel'
import { EditorLayout } from '../components/templates/EditorLayout'
import { PageLayout } from '../components/templates/PageLayout'
import { delegateWorkflowApi } from '../delegateWorkflows/api'
import { emptyDelegateDrawing } from '../delegateWorkflows/drawing'
import { useWorkflowEditor } from '../workflows/useWorkflowEditor'

const BackLink = () => (
  <Link to="/delegate-workflows" className="text-sm text-muted hover:text-fg">
    ← Delegate workflows
  </Link>
)

const DelegateWorkflowEditorPage = () => {
  const { delegateWorkflowId } = Route.useParams()
  const editor = useWorkflowEditor(
    delegateWorkflowId,
    'existing',
    null,
    delegateWorkflowApi,
    emptyDelegateDrawing,
  )

  if (editor.state.status === 'loading') {
    return (
      <EditorLayout title="Delegate workflow" subtitle="Loading…" current="delegate-workflows">
        <p className="text-sm">
          <BackLink />
        </p>
        <p className="text-sm text-muted">Loading delegate workflow…</p>
      </EditorLayout>
    )
  }

  if (editor.state.status === 'not-found' || editor.state.status === 'error') {
    return (
      <PageLayout
        title={editor.state.status === 'not-found' ? 'Delegate workflow not found' : 'Delegate workflow'}
        subtitle={
          editor.state.status === 'not-found'
            ? 'This link does not match a saved delegate workflow.'
            : 'Could not load'
        }
        current="delegate-workflows"
      >
        <p className="text-sm">
          <BackLink />
        </p>
        <p className="border border-line bg-surface px-5 py-6 text-sm text-signal">{editor.state.message}</p>
      </PageLayout>
    )
  }

  return (
    <EditorLayout
      title={editor.state.drawing.name}
      subtitle="Edit the drawing and save the whole graph."
      current="delegate-workflows"
      actions={<BackLink />}
    >
      <DelegateWorkflowEditor
        drawing={editor.state.drawing}
        dirty={editor.state.dirty}
        saving={editor.state.saving}
        refusalMessage={editor.state.refusal?.message ?? null}
        highlight={editor.state.refusal}
        conflictOpen={editor.state.conflictOpen}
        saveError={editor.state.saveError}
        exists={editor.state.exists}
        versionPanel={
          editor.state.exists ? (
            <WorkflowVersionPanel
              workflowId={delegateWorkflowId}
              reloadKey={editor.state.version}
              api={delegateWorkflowApi}
            />
          ) : null
        }
        onChangeDrawing={editor.setDrawing}
        onChangeName={editor.setName}
        onSave={editor.save}
        onOverwrite={editor.overwrite}
        onDiscardRemote={editor.discardRemote}
        onDismissConflict={editor.dismissConflict}
      />
    </EditorLayout>
  )
}

export const Route = createFileRoute('/delegate-workflows/$delegateWorkflowId')({
  component: DelegateWorkflowEditorPage,
})
