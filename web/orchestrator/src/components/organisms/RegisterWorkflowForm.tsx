import { useState, type FormEvent } from 'react'
import { type DrawingApi, workflowApi } from '../../workflows/api'
import {
  WorkflowSourceFields,
  emptySourceDraft,
  parseSourceDraft,
} from '../molecules/WorkflowSourceFields'

type RegisterWorkflowFormProps = {
  readonly onRegistered: (workflowId: string) => void
  readonly onCancel: () => void
  readonly api?: DrawingApi
  /** The definition file the registered directory must contain. */
  readonly definitionFile?: string
}

/** Registers a workflow that already lives in a git repository (repository | subpath | ref). */
export const RegisterWorkflowForm = ({
  onRegistered,
  onCancel,
  api = workflowApi,
  definitionFile = 'workflow.yaml',
}: RegisterWorkflowFormProps) => {
  const [draft, setDraft] = useState(emptySourceDraft)
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)
    const parsed = parseSourceDraft(draft)
    if ('error' in parsed) {
      setError(parsed.error)
      return
    }
    setSaving(true)
    const id = crypto.randomUUID()
    try {
      await api.register({ id, source: parsed.source })
      onRegistered(id)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not register workflow')
      setSaving(false)
    }
  }

  return (
    <form
      onSubmit={(event) => {
        void handleSubmit(event)
      }}
      className="flex flex-col gap-4 border border-line bg-surface px-5 py-5"
    >
      <p className="text-sm text-muted">
        Register a directory (containing <span className="font-mono">{definitionFile}</span>) from a git
        repository. Newer commits on the ref appear as unpublished versions.
      </p>
      <WorkflowSourceFields value={draft} disabled={saving} onChange={setDraft} />
      {error ? <p className="text-sm text-signal">{error}</p> : null}
      <div className="flex gap-2">
        <button
          type="submit"
          disabled={saving}
          className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          {saving ? 'Registering…' : 'Register'}
        </button>
        <button
          type="button"
          disabled={saving}
          onClick={onCancel}
          className="border border-line px-4 py-2 text-xs tracking-[0.16em] text-fg uppercase disabled:opacity-50"
        >
          Cancel
        </button>
      </div>
    </form>
  )
}
