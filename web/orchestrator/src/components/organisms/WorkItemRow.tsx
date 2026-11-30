import { Link } from '@tanstack/react-router'
import type { TrackedWorkItem } from '../../workItems/types'
import { NodeId } from '../atoms/NodeId'
import { StatusMark } from '../atoms/StatusMark'
import { Fact } from '../molecules/Fact'

type WorkItemRowProps = {
  readonly item: TrackedWorkItem
  readonly compact?: boolean
  readonly onHide?: (() => void) | undefined
  readonly hideBusy?: boolean
}

const toneForStatus = (status: TrackedWorkItem['status']) => {
  switch (status) {
    case 'pending':
      return 'stale' as const
    case 'claimed':
    case 'running':
    case 'executing':
      return 'live' as const
    case 'needs-attention':
      return 'stale' as const
    case 'succeeded':
      return 'live' as const
    case 'failed':
    case 'canceled':
      return 'quiet' as const
  }
}

export const WorkItemRow = ({
  item,
  compact = false,
  onHide,
  hideBusy = false,
}: WorkItemRowProps) => {
  const linkClassName = compact
    ? 'flex flex-col gap-2 no-underline'
    : 'grid items-center gap-4 no-underline sm:grid-cols-[minmax(0,1fr)_auto]'

  const body = (
    <Link
      to="/work-items/$workItemId"
      params={{ workItemId: item.id }}
      className={linkClassName}
    >
      <div className="flex flex-wrap items-center justify-between gap-3">
        <NodeId id={item.id} />
        <StatusMark tone={toneForStatus(item.status)} label={item.status} />
      </div>
      {compact ? null : (
        <div className="flex flex-wrap gap-6">
          <Fact label="Holder" value={item.holderId === null ? '—' : item.holderId.slice(0, 8)} />
        </div>
      )}
    </Link>
  )

  if (onHide === undefined) {
    return (
      <div
        className={
          compact
            ? 'border border-line bg-ink px-3 py-3'
            : 'border border-line bg-surface px-5 py-4'
        }
      >
        {body}
      </div>
    )
  }

  return (
    <div
      className={
        compact
          ? 'flex flex-col gap-2 border border-line bg-ink px-3 py-3'
          : 'flex flex-col gap-3 border border-line bg-surface px-5 py-4'
      }
    >
      {body}
      <button
        type="button"
        disabled={hideBusy}
        onClick={onHide}
        className="self-start border border-line px-3 py-1 text-xs tracking-[0.16em] text-muted uppercase hover:text-fg disabled:opacity-50"
      >
        Hide
      </button>
    </div>
  )
}
