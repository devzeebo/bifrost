import { useState, type FormEvent } from 'react'
import type { RepositoryInput } from '../../projects/types'

type RepositoryFormProps = {
  readonly initial?: RepositoryInput
  readonly submitLabel: string
  readonly busyLabel: string
  readonly onSubmit: (input: RepositoryInput) => Promise<void>
  readonly onCancel: () => void
}

const emptyRepository: RepositoryInput = { name: '', url: '', defaultBranch: 'main' }

/** Name, URL, and default branch of a repository; shared by register and edit. */
export const RepositoryForm = ({
  initial = emptyRepository,
  submitLabel,
  busyLabel,
  onSubmit,
  onCancel,
}: RepositoryFormProps) => {
  const [draft, setDraft] = useState(initial)
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)
    const input = {
      name: draft.name.trim(),
      url: draft.url.trim(),
      defaultBranch: draft.defaultBranch.trim(),
    }
    if (input.name === '') {
      setError('Name is required.')
      return
    }
    if (input.url === '') {
      setError('URL is required.')
      return
    }
    if (input.defaultBranch === '') {
      setError('Default branch is required.')
      return
    }
    setSaving(true)
    try {
      await onSubmit(input)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save repository')
    } finally {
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
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-[1fr_2fr_1fr]">
        <Field
          label="Name"
          value={draft.name}
          disabled={saving}
          onChange={(name) => setDraft({ ...draft, name })}
        />
        <Field
          label="URL"
          value={draft.url}
          disabled={saving}
          onChange={(url) => setDraft({ ...draft, url })}
        />
        <Field
          label="Default branch"
          value={draft.defaultBranch}
          disabled={saving}
          onChange={(defaultBranch) => setDraft({ ...draft, defaultBranch })}
        />
      </div>
      {error ? <p className="text-sm text-signal">{error}</p> : null}
      <div className="flex gap-2">
        <button
          type="submit"
          disabled={saving}
          className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          {saving ? busyLabel : submitLabel}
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

type FieldProps = {
  readonly label: string
  readonly value: string
  readonly disabled: boolean
  readonly onChange: (value: string) => void
}

const Field = ({ label, value, disabled, onChange }: FieldProps) => (
  <label className="flex flex-col gap-2">
    <span className="text-xs tracking-[0.16em] text-muted uppercase">{label}</span>
    <input
      value={value}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
      className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
    />
  </label>
)
