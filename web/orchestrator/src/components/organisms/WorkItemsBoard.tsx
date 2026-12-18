import { useState } from 'react'
import type { TrackedWorkItem } from '../../workItems/types'
import { ConfirmDialog } from '../molecules/ConfirmDialog'
import { WorkItemRow } from './WorkItemRow'

type Column = {
  readonly title: string
  readonly empty: string
  readonly items: readonly TrackedWorkItem[]
  readonly onHideItem?: ((item: TrackedWorkItem) => void) | undefined
  readonly onDismissAll?: (() => void) | undefined
}

type WorkItemsBoardProps = {
  readonly pending: readonly TrackedWorkItem[]
  readonly paused: readonly TrackedWorkItem[]
  readonly inProgress: readonly TrackedWorkItem[]
  readonly done: readonly TrackedWorkItem[]
  readonly failed: readonly TrackedWorkItem[]
  readonly onHideDone?: (item: TrackedWorkItem) => Promise<void>
  readonly onDismissFailed?: () => Promise<void>
}

export const WorkItemsBoard = ({
  pending,
  paused,
  inProgress,
  done,
  failed,
  onHideDone,
  onDismissFailed,
}: WorkItemsBoardProps) => {
  const [pendingHide, setPendingHide] = useState<TrackedWorkItem | null>(null)
  const [pendingDismissAll, setPendingDismissAll] = useState(false)
  const [hideBusy, setHideBusy] = useState(false)
  const [dismissBusy, setDismissBusy] = useState(false)
  const [actionError, setActionError] = useState<string | null>(null)

  const columns: readonly Column[] = [
    { title: 'Pending', empty: 'No pending work items.', items: pending },
    { title: 'Paused', empty: 'No paused work items.', items: paused },
    { title: 'In progress', empty: 'No in-progress work items.', items: inProgress },
    {
      title: 'Done',
      empty: 'No completed work items.',
      items: done,
      onHideItem:
        onHideDone === undefined
          ? undefined
          : (item) => {
              setActionError(null)
              setPendingHide(item)
            },
    },
    {
      title: 'Failed',
      empty: 'No failed work items.',
      items: failed,
      onDismissAll:
        onDismissFailed === undefined
          ? undefined
          : () => {
              setActionError(null)
              setPendingDismissAll(true)
            },
    },
  ]

  return (
    <section className="flex flex-col gap-3">
      <h2 className="text-xs tracking-[0.16em] text-muted uppercase">Board</h2>
      {actionError !== null ? <p className="text-sm text-muted">{actionError}</p> : null}
      <div className="overflow-x-auto">
        <div className="grid min-w-[64rem] grid-cols-5 gap-3">
          {columns.map((column) => (
            <BoardColumn
              key={column.title}
              column={column}
              hideBusy={hideBusy && pendingHide !== null}
              dismissBusy={dismissBusy}
            />
          ))}
        </div>
      </div>
      {pendingHide !== null ? (
        <ConfirmDialog
          title="Hide work item"
          message="Hide this completed work item from the board? You can still open it by id."
          confirmLabel="Hide"
          busy={hideBusy}
          onConfirm={() => {
            if (onHideDone === undefined) {
              setPendingHide(null)
              return
            }
            setHideBusy(true)
            void onHideDone(pendingHide)
              .then(() => {
                setPendingHide(null)
                setActionError(null)
              })
              .catch((error: unknown) => {
                setActionError(error instanceof Error ? error.message : 'Hide failed')
              })
              .finally(() => {
                setHideBusy(false)
              })
          }}
          onCancel={() => {
            if (hideBusy) {
              return
            }
            setPendingHide(null)
          }}
        />
      ) : null}
      {pendingDismissAll ? (
        <ConfirmDialog
          title="Dismiss all failed work items"
          message="Dismiss every failed work item from the board? You can still open each one by id."
          confirmLabel="Dismiss"
          busy={dismissBusy}
          onConfirm={() => {
            if (onDismissFailed === undefined) {
              setPendingDismissAll(false)
              return
            }
            setDismissBusy(true)
            void onDismissFailed()
              .then(() => {
                setPendingDismissAll(false)
                setActionError(null)
              })
              .catch((error: unknown) => {
                setPendingDismissAll(false)
                setActionError(error instanceof Error ? error.message : 'Dismiss failed')
              })
              .finally(() => {
                setDismissBusy(false)
              })
          }}
          onCancel={() => {
            if (dismissBusy) {
              return
            }
            setPendingDismissAll(false)
          }}
        />
      ) : null}
    </section>
  )
}

const BoardColumn = ({
  column,
  hideBusy,
  dismissBusy,
}: {
  readonly column: Column
  readonly hideBusy: boolean
  readonly dismissBusy: boolean
}) => (
  <div className="flex flex-col gap-3 border border-line bg-surface px-3 py-4">
    <div className="flex items-baseline justify-between gap-2">
      <h3 className="text-xs tracking-[0.14em] text-muted uppercase">{column.title}</h3>
      <div className="flex items-center gap-2">
        {column.onDismissAll !== undefined && column.items.length > 0 ? (
          <button
            type="button"
            disabled={dismissBusy}
            onClick={column.onDismissAll}
            className="border border-line px-3 py-1 text-xs tracking-[0.16em] text-muted uppercase hover:text-fg disabled:opacity-50"
          >
            Dismiss all
          </button>
        ) : null}
        <span className="text-xs text-muted">{column.items.length}</span>
      </div>
    </div>
    {column.items.length === 0 ? (
      <p className="px-2 py-4 text-sm text-muted">{column.empty}</p>
    ) : (
      <ul className="flex flex-col gap-2">
        {column.items.map((item) => (
          <li key={item.id}>
            <WorkItemRow
              item={item}
              compact
              {...(column.onHideItem === undefined
                ? {}
                : { onHide: () => column.onHideItem?.(item) })}
              hideBusy={hideBusy}
            />
          </li>
        ))}
      </ul>
    )}
  </div>
)
