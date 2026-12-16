import { useState, type FormEvent } from 'react'
import type { ProjectSummary } from '../../projects/types'

type CreateSecretFormProps = {
  readonly projects: readonly ProjectSummary[]
  readonly defaultProjectId?: string
  readonly onSubmit: (input: {
    readonly name: string
    readonly value: string
    readonly projectId: string | null
  }) => Promise<void>
  readonly onCancel: () => void
}

export const CreateSecretForm = ({
  projects,
  defaultProjectId,
  onSubmit,
  onCancel,
}: CreateSecretFormProps) => {
  const [name, setName] = useState('')
  const [value, setValue] = useState('')
  const [projectId, setProjectId] = useState(defaultProjectId ?? '')
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)
    if (name.trim() === '') {
      setError('Name is required.')
      return
    }
    if (value === '') {
      setError('Value is required.')
      return
    }
    setSaving(true)
    try {
      await onSubmit({
        name: name.trim(),
        value,
        projectId: projectId === '' ? null : projectId,
      })
      setValue('')
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not create secret')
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
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Name</span>
        <input
          value={name}
          disabled={saving}
          onChange={(event) => setName(event.target.value)}
          className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Value</span>
        <input
          type="password"
          autoComplete="new-password"
          value={value}
          disabled={saving}
          onChange={(event) => setValue(event.target.value)}
          className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Scope</span>
        <select
          value={projectId}
          disabled={saving || defaultProjectId !== undefined}
          onChange={(event) => setProjectId(event.target.value)}
          className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        >
          <option value="">Global</option>
          {projects.map((project) => (
            <option key={project.id} value={project.id}>
              {project.name}
            </option>
          ))}
        </select>
      </label>
      {error ? <p className="text-sm text-signal">{error}</p> : null}
      <div className="flex gap-2">
        <button
          type="submit"
          disabled={saving}
          className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          {saving ? 'Creating…' : 'Create secret'}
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
