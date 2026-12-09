import { useState } from 'react'
import type { RepositoryInput, RepositorySummary } from '../../projects/types'
import { ConfirmDialog } from '../molecules/ConfirmDialog'
import { RepositoryForm } from './RepositoryForm'

type RepositoryLibraryProps = {
  readonly items: readonly RepositorySummary[]
  readonly onUpdate: (id: string, input: RepositoryInput) => Promise<void>
  readonly onRemove: (id: string) => void
}

export const RepositoryLibrary = ({ items, onUpdate, onRemove }: RepositoryLibraryProps) => {
  const [editingId, setEditingId] = useState<string | null>(null)
  const [pendingRemoveId, setPendingRemoveId] = useState<string | null>(null)

  if (items.length === 0) {
    return (
      <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">
        No repositories registered yet. Register one to link it to projects and use it as a workflow
        source.
      </p>
    )
  }

  return (
    <>
      <ul className="flex flex-col border border-line">
        {items.map((item) =>
          editingId === item.id ? (
            <li key={item.id} className="border-b border-line p-3 last:border-b-0">
              <RepositoryForm
                initial={{ name: item.name, url: item.url, defaultBranch: item.defaultBranch }}
                submitLabel="Save"
                busyLabel="Saving…"
                onSubmit={async (input) => {
                  await onUpdate(item.id, input)
                  setEditingId(null)
                }}
                onCancel={() => setEditingId(null)}
              />
            </li>
          ) : (
            <li
              key={item.id}
              className="flex items-center justify-between gap-4 border-b border-line px-5 py-4 last:border-b-0"
            >
              <span className="flex min-w-0 flex-col gap-0.5">
                <span className="text-fg">{item.name}</span>
                <span className="truncate font-mono text-xs text-muted">
                  {item.url} @ {item.defaultBranch}
                </span>
              </span>
              <span className="flex shrink-0 gap-2">
                <button
                  type="button"
                  className="border border-line px-3 py-1 text-xs tracking-[0.12em] text-fg uppercase"
                  onClick={() => setEditingId(item.id)}
                >
                  Edit
                </button>
                <button
                  type="button"
                  className="border border-line px-3 py-1 text-xs tracking-[0.12em] text-signal uppercase"
                  onClick={() => setPendingRemoveId(item.id)}
                >
                  Remove
                </button>
              </span>
            </li>
          ),
        )}
      </ul>
      {pendingRemoveId !== null ? (
        <ConfirmDialog
          title="Remove repository"
          message="Remove this repository? It must not be linked to any project."
          confirmLabel="Remove"
          danger
          onConfirm={() => {
            const id = pendingRemoveId
            setPendingRemoveId(null)
            onRemove(id)
          }}
          onCancel={() => setPendingRemoveId(null)}
        />
      ) : null}
    </>
  )
}
