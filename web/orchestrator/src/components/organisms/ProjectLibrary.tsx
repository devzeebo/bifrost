import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import type { ProjectSummary } from '../../projects/types'
import { ConfirmDialog } from '../molecules/ConfirmDialog'

type ProjectLibraryProps = {
  readonly items: readonly ProjectSummary[]
  readonly onArchive: (id: string) => void
  readonly onRestore: (id: string) => void
}

export const ProjectLibrary = ({ items, onArchive, onRestore }: ProjectLibraryProps) => {
  const [pendingArchiveId, setPendingArchiveId] = useState<string | null>(null)

  if (items.length === 0) {
    return (
      <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">
        No projects yet. Create one to group repositories.
      </p>
    )
  }

  return (
    <>
      <ul className="flex flex-col border border-line">
        {items.map((item) => (
          <li
            key={item.id}
            className="flex items-center justify-between gap-4 border-b border-line px-5 py-4 last:border-b-0 hover:bg-surface"
          >
            <Link
              to="/projects/$projectId"
              params={{ projectId: item.id }}
              className="flex min-w-0 flex-1 items-center justify-between gap-4"
            >
              <span className="flex min-w-0 flex-col gap-0.5">
                <span className="text-fg">{item.name}</span>
                {item.description !== '' ? (
                  <span className="truncate text-xs text-muted">{item.description}</span>
                ) : null}
              </span>
              <span className="flex shrink-0 items-center gap-3">
                {item.isArchived ? (
                  <span className="border border-line px-1.5 text-[0.65rem] tracking-[0.12em] text-muted uppercase">
                    Archived
                  </span>
                ) : null}
                <span className="text-xs text-muted">
                  {item.repositoryCount} {item.repositoryCount === 1 ? 'repository' : 'repositories'}
                </span>
              </span>
            </Link>
            {item.isArchived ? (
              <button
                type="button"
                className="border border-line px-3 py-1 text-xs tracking-[0.12em] text-fg uppercase"
                onClick={() => onRestore(item.id)}
              >
                Restore
              </button>
            ) : (
              <button
                type="button"
                className="border border-line px-3 py-1 text-xs tracking-[0.12em] text-signal uppercase"
                onClick={() => setPendingArchiveId(item.id)}
              >
                Archive
              </button>
            )}
          </li>
        ))}
      </ul>
      {pendingArchiveId !== null ? (
        <ConfirmDialog
          title="Archive project"
          message="Archive this project? Archived projects are hidden and cannot be edited until restored."
          confirmLabel="Archive"
          danger
          onConfirm={() => {
            const id = pendingArchiveId
            setPendingArchiveId(null)
            onArchive(id)
          }}
          onCancel={() => setPendingArchiveId(null)}
        />
      ) : null}
    </>
  )
}
