import { useState, type FormEvent } from 'react'
import { secretScopeLabel } from '../../secrets/api'
import type { SecretDetail } from '../../secrets/types'
import { ConfirmDialog } from '../molecules/ConfirmDialog'

type SecretDetailsPanelProps = {
  readonly secret: SecretDetail
  readonly onRename: (name: string) => Promise<void>
  readonly onReplaceValue: (value: string) => Promise<void>
  readonly onDelete: () => Promise<void>
}

export const SecretDetailsPanel = ({
  secret,
  onRename,
  onReplaceValue,
  onDelete,
}: SecretDetailsPanelProps) => {
  const [name, setName] = useState(secret.name)
  const [value, setValue] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)
  const [confirmDelete, setConfirmDelete] = useState(false)

  const rename = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)
    if (name.trim() === '') {
      setError('Name is required.')
      return
    }
    setSaving(true)
    try {
      await onRename(name.trim())
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not rename secret')
    } finally {
      setSaving(false)
    }
  }

  const replace = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)
    if (value === '') {
      setError('Value is required.')
      return
    }
    setSaving(true)
    try {
      await onReplaceValue(value)
      setValue('')
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not replace secret value')
    } finally {
      setSaving(false)
    }
  }

  return (
    <div className="flex flex-col gap-6">
      <p className="text-sm text-muted">
        {secretScopeLabel(secret)}. Stored values are never shown after save.
      </p>
      <form
        onSubmit={(event) => {
          void rename(event)
        }}
        className="flex flex-col gap-3 border border-line bg-surface px-5 py-5"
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
        <button
          type="submit"
          disabled={saving}
          className="self-start border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          Save name
        </button>
      </form>
      <form
        onSubmit={(event) => {
          void replace(event)
        }}
        className="flex flex-col gap-3 border border-line bg-surface px-5 py-5"
      >
        <label className="flex flex-col gap-2">
          <span className="text-xs tracking-[0.16em] text-muted uppercase">Replace value</span>
          <input
            type="password"
            autoComplete="new-password"
            value={value}
            disabled={saving}
            onChange={(event) => setValue(event.target.value)}
            className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
          />
        </label>
        <button
          type="submit"
          disabled={saving}
          className="self-start border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          Save value
        </button>
      </form>
      {error ? <p className="text-sm text-signal">{error}</p> : null}
      <button
        type="button"
        disabled={saving}
        onClick={() => setConfirmDelete(true)}
        className="self-start border border-line px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
      >
        Delete secret
      </button>
      {confirmDelete ? (
        <ConfirmDialog
          title="Delete secret"
          message="Delete this secret? Scripts that request it will fail until it is created again."
          confirmLabel="Delete"
          danger
          onConfirm={() => {
            setConfirmDelete(false)
            void onDelete()
          }}
          onCancel={() => setConfirmDelete(false)}
        />
      ) : null}
    </div>
  )
}
