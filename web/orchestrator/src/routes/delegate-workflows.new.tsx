import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router'
import {
  WorkflowSourceFields,
  emptySourceDraft,
  parseSourceDraft,
} from '../components/molecules/WorkflowSourceFields'
import { DelegateWorkflowEditor } from '../components/organisms/DelegateWorkflowEditor'
import { EditorLayout } from '../components/templates/EditorLayout'
import { delegateWorkflowApi } from '../delegateWorkflows/api'
import { emptyDelegateDrawing } from '../delegateWorkflows/drawing'
import { useWorkflowEditor } from '../workflows/useWorkflowEditor'

const NewDelegateWorkflowPage = () => {
  const navigate = useNavigate()
  const delegateWorkflowId = useMemo(() => crypto.randomUUID(), [])
  const [sourceDraft, setSourceDraft] = useState(emptySourceDraft)
  const parsedSource = parseSourceDraft(sourceDraft)
  const editor = useWorkflowEditor(
    delegateWorkflowId,
    'new',
    'source' in parsedSource ? parsedSource.source : null,
    delegateWorkflowApi,
    emptyDelegateDrawing,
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
      <EditorLayout title="New delegate workflow" subtitle="Loading…" current="delegate-workflows">
        <p className="text-sm text-muted">Preparing editor…</p>
      </EditorLayout>
    )
  }

  return (
    <EditorLayout
      title="New delegate workflow"
      subtitle="Chain workflows, add transformers between them, and save the whole drawing."
      current="delegate-workflows"
      actions={
        <Link to="/delegate-workflows" className="text-sm text-muted hover:text-fg">
          ← Delegate workflows
        </Link>
      }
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
        sourcePanel={
          <div className="flex flex-col gap-2">
            <p className="text-xs text-muted">
              Where the delegate workflow is committed (repository, directory and branch or tag). Required.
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
              to: '/delegate-workflows/$delegateWorkflowId',
              params: { delegateWorkflowId },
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

export const Route = createFileRoute('/delegate-workflows/new')({
  component: NewDelegateWorkflowPage,
})
