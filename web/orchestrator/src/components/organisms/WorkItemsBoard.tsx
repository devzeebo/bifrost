import { useState } from 'react'
import type { TrackedWorkItem } from '../../workItems/types'
import { ConfirmDialog } from '../molecules/ConfirmDialog'
import { WorkItemRow } from './WorkItemRow'

type Column = {
  readonly title: string
  readonly empty: string
  readonly items: readonly TrackedWorkItem[]
  readonly onHideItem?: ((item: TrackedWorkItem) => void) | undefined
}

type WorkItemsBoardProps = {
  readonly pending: readonly TrackedWorkItem[]
  readonly paused: readonly TrackedWorkItem[]
  readonly inProgress: readonly TrackedWorkItem[]
  readonly done: readonly TrackedWorkItem[]
  readonly failed: readonly TrackedWorkItem[]
  readonly onHideDone?: (item: TrackedWorkItem) => Promise<void>
}

export const WorkItemsBoard = ({
  pending,
  paused,
  inProgress,
  done,
  failed,
  onHideDone,
}: WorkItemsBoardProps) => {
  const [pendingHide, setPendingHide] = useState<TrackedWorkItem | null>(null)
  const [hideBusy, setHideBusy] = useState(false)
  const [hideError, setHideError] = useState<string | null>(null)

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
              setHideError(null)
              setPendingHide(item)
            },
    },
    { title: 'Failed', empty: 'No failed work items.', items: failed },
  ]

  return (
    <section className="flex flex-col gap-3">
      <h2 className="text-xs tracking-[0.16em] text-muted uppercase">Board</h2>
      {hideError !== null ? <p className="text-sm text-muted">{hideError}</p> : null}
      <div className="overflow-x-auto">
        <div className="grid min-w-[64rem] grid-cols-5 gap-3">
          {columns.map((column) => (
            <BoardColumn
              key={column.title}
              column={column}
              hideBusy={hideBusy && pendingHide !== null}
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
                setHideError(null)
              })
              .catch((error: unknown) => {
                setHideError(error instanceof Error ? error.message : 'Hide failed')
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
    </section>
  )
}

const BoardColumn = ({
  column,
  hideBusy,
}: {
  readonly column: Column
  readonly hideBusy: boolean
}) => (
  <div className="flex flex-col gap-3 border border-line bg-surface px-3 py-4">
    <div className="flex items-baseline justify-between gap-2">
      <h3 className="text-xs tracking-[0.14em] text-muted uppercase">{column.title}</h3>
      <span className="text-xs text-muted">{column.items.length}</span>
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
