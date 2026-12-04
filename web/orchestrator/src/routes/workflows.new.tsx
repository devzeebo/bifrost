import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router'
import {
  WorkflowSourceFields,
  emptySourceDraft,
  parseSourceDraft,
} from '../components/molecules/WorkflowSourceFields'
import { WorkflowEditor } from '../components/organisms/WorkflowEditor'
import { EditorLayout } from '../components/templates/EditorLayout'
import { useWorkflowEditor } from '../workflows/useWorkflowEditor'

const NewWorkflowPage = () => {
  const navigate = useNavigate()
  const workflowId = useMemo(() => crypto.randomUUID(), [])
  const [sourceDraft, setSourceDraft] = useState(emptySourceDraft)
  const parsedSource = parseSourceDraft(sourceDraft)
  const editor = useWorkflowEditor(
    workflowId,
    'new',
    'source' in parsedSource ? parsedSource.source : null,
  )
  const mountedRef = useRef(true)

  useEffect(() => {
    mountedRef.current = true
    return () => {
      mountedRef.current = false
    }
  }, [])

  if (editor.state.status !== 'ready') {
    return (
      <EditorLayout title="New workflow" subtitle="Loading…">
        <p className="text-sm text-muted">Preparing editor…</p>
      </EditorLayout>
    )
  }

  return (
    <EditorLayout
      title="New workflow"
      subtitle="Place nodes, connect ports, and save the whole drawing."
      actions={
        <Link to="/workflows" className="text-sm text-muted hover:text-fg">
          ← Workflows
        </Link>
      }
    >
      <WorkflowEditor
        drawing={editor.state.drawing}
        dirty={editor.state.dirty}
        saving={editor.state.saving}
        refusalMessage={editor.state.refusal?.message ?? null}
        highlight={editor.state.refusal}
        conflictOpen={editor.state.conflictOpen}
        saveError={editor.state.saveError}
        exists={editor.state.exists}
        sourcePanel={
          <div className="flex flex-col gap-2">
            <p className="text-xs text-muted">
              Where the workflow is committed (repository, directory and branch or tag). Required.
            </p>
            <WorkflowSourceFields
              value={sourceDraft}
              disabled={editor.state.saving}
              onChange={setSourceDraft}
            />
          </div>
        }
        onChangeDrawing={editor.setDrawing}
        onChangeName={editor.setName}
        onSave={async () => {
          const saved = await editor.save()
          if (saved && mountedRef.current) {
            await navigate({
              to: '/workflows/$workflowId',
              params: { workflowId },
              // The editor's blocker still holds the pre-save dirty flag until the next render.
              ignoreBlocker: true,
            })
          }
          return saved
        }}
        onOverwrite={editor.overwrite}
        onDiscardRemote={editor.discardRemote}
        onDismissConflict={editor.dismissConflict}
      />
    </EditorLayout>
  )
}

export const Route = createFileRoute('/workflows/new')({
  component: NewWorkflowPage,
})
