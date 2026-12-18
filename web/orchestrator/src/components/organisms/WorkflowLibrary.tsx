import { useState, type ReactNode } from 'react'
import { Link } from '@tanstack/react-router'
import type { WorkflowSummary } from '../../workflows/types'
import { ConfirmDialog } from '../molecules/ConfirmDialog'
import { formatSource } from './WorkflowVersionPanel'

type WorkflowLibraryProps = {
  readonly items: readonly WorkflowSummary[]
  readonly onDelete: (id: string) => void
  /** Which editor a row opens; delegate workflows reuse this list. */
  readonly kind?: 'workflow' | 'delegate-workflow'
}

export const WorkflowLibrary = ({ items, onDelete, kind = 'workflow' }: WorkflowLibraryProps) => {
  const noun = kind === 'workflow' ? 'workflow' : 'delegate workflow'
  const [pendingDeleteId, setPendingDeleteId] = useState<string | null>(null)

  if (items.length === 0) {
    return (
      <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">
        No {noun}s yet. Create one to place nodes on the canvas.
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
            <EditLink kind={kind} id={item.id}>
              <span className="flex min-w-0 flex-col gap-0.5">
                <span className="text-fg">{item.name}</span>
                <span className="truncate font-mono text-xs text-muted">
                  {formatSource(item.source)}
                </span>
              </span>
              <span className="flex shrink-0 items-center gap-3">
                <PublishState item={item} />
                <span className="font-mono text-xs text-muted">{item.id.slice(0, 8)}</span>
              </span>
            </EditLink>
            <button
              type="button"
              className="border border-line px-3 py-1 text-xs tracking-[0.12em] text-signal uppercase"
              onClick={() => {
                setPendingDeleteId(item.id)
              }}
            >
              Delete
            </button>
          </li>
        ))}
      </ul>
      {pendingDeleteId !== null ? (
        <ConfirmDialog
          title={`Delete ${noun}`}
          message={`Delete this ${noun}?`}
          confirmLabel="Delete"
          danger
          onConfirm={() => {
            const id = pendingDeleteId
            setPendingDeleteId(null)
            onDelete(id)
          }}
          onCancel={() => setPendingDeleteId(null)}
        />
      ) : null}
    </>
  )
}

const EditLink = ({
  kind,
  id,
  children,
}: {
  readonly kind: 'workflow' | 'delegate-workflow'
  readonly id: string
  readonly children: ReactNode
}) => {
  const className = 'flex min-w-0 flex-1 items-center justify-between gap-4'
  return kind === 'workflow' ? (
    <Link to="/workflows/$workflowId" params={{ workflowId: id }} className={className}>
      {children}
    </Link>
  ) : (
    <Link
      to="/delegate-workflows/$delegateWorkflowId"
      params={{ delegateWorkflowId: id }}
      className={className}
    >
      {children}
    </Link>
  )
}

const PublishState = ({ item }: { readonly item: WorkflowSummary }) => {
  if (item.publishedVersion === null) {
    return (
      <span className="border border-line px-1.5 text-[0.65rem] tracking-[0.12em] text-muted uppercase">
        Unpublished
      </span>
    )
  }
  return (
    <span className="flex items-center gap-2">
      <span className="border border-signal-dim px-1.5 text-[0.65rem] tracking-[0.12em] text-signal uppercase">
        Published v{item.publishedVersion}
      </span>
      {item.hasUnpublishedChanges ? (
        <span className="text-[0.65rem] tracking-[0.12em] text-muted uppercase">
          Newer v{item.headVersion}
        </span>
      ) : null}
    </span>
  )
}
