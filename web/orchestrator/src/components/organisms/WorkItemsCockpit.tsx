import { useEffect, useState, type ReactNode } from 'react'
import { Link } from '@tanstack/react-router'
import { formatElapsed, waitingSince, type CockpitSections } from '../../workItems/cockpit'
import type { WorkItemSummary } from '../../workItems/types'
import { NodeId } from '../atoms/NodeId'
import { CockpitStatusStrip, type CockpitGauge } from '../molecules/CockpitStatusStrip'
import { ConfirmDialog } from '../molecules/ConfirmDialog'
import { WorkItemRow } from './WorkItemRow'

type WorkItemsCockpitProps = CockpitSections & {
  readonly onHideFinished?: (item: WorkItemSummary) => Promise<void>
}

type SectionId = 'needs-you' | 'failed' | 'under-way' | 'not-started' | 'finished'

const sectionDomId = (id: SectionId) => `cockpit-${id}`

export const WorkItemsCockpit = ({
  needsYou,
  failed,
  underWay,
  notStarted,
  finished,
  onHideFinished,
}: WorkItemsCockpitProps) => {
  const now = useNow()
  const [finishedOpen, setFinishedOpen] = useState(false)
  const [pendingHide, setPendingHide] = useState<WorkItemSummary | null>(null)
  const [hideBusy, setHideBusy] = useState(false)
  const [hideError, setHideError] = useState<string | null>(null)

  const gauges: readonly CockpitGauge[] = [
    { id: 'needs-you', label: 'need you', count: needsYou.length, tone: 'attention' },
    { id: 'failed', label: 'failed', count: failed.length, tone: 'alert' },
    { id: 'under-way', label: 'under way', count: underWay.length, tone: 'quiet' },
    { id: 'not-started', label: 'not started', count: notStarted.length, tone: 'quiet' },
    { id: 'finished', label: 'finished', count: finished.length, tone: 'quiet' },
  ]

  const jumpTo = (id: string) => {
    if (id === 'finished') {
      setFinishedOpen(true)
    }
    document.getElementById(sectionDomId(id as SectionId))?.scrollIntoView?.({ behavior: 'smooth' })
  }

  return (
    <section className="flex flex-col gap-6">
      <CockpitStatusStrip gauges={gauges} onSelect={jumpTo} />

      <CockpitSection id="needs-you" title="Needs you" count={needsYou.length} accent="attention">
        {needsYou.length === 0 ? (
          <p className="px-1 text-sm text-muted">Nothing needs you.</p>
        ) : (
          <ul className="flex flex-col gap-2">
            {needsYou.map((item) => (
              <li key={item.id}>
                <AttentionRow item={item} now={now} />
              </li>
            ))}
          </ul>
        )}
      </CockpitSection>

      <CockpitSection id="failed" title="Failed" count={failed.length} accent="alert">
        {failed.length === 0 ? null : (
          <ul className="flex flex-col gap-2">
            {failed.map((item) => (
              <li key={item.id}>
                <FailedRow item={item} now={now} />
              </li>
            ))}
          </ul>
        )}
      </CockpitSection>

      <CockpitSection id="under-way" title="Under way" count={underWay.length} accent="quiet">
        {underWay.length === 0 ? null : (
          <ul className="flex flex-col">
            {underWay.map((item) => (
              <li key={item.id}>
                <UnderWayRow item={item} now={now} />
              </li>
            ))}
          </ul>
        )}
      </CockpitSection>

      <CockpitSection id="not-started" title="Not started" count={notStarted.length} accent="quiet">
        {notStarted.length === 0 ? null : (
          <ul className="flex flex-wrap gap-x-5 gap-y-2 px-1">
            {notStarted.map((item) => (
              <li key={item.id}>
                <NotStartedChip item={item} />
              </li>
            ))}
          </ul>
        )}
      </CockpitSection>

      <section id={sectionDomId('finished')} className="flex flex-col gap-3 border-t border-line pt-4">
        <button
          type="button"
          aria-expanded={finishedOpen}
          onClick={() => setFinishedOpen((open) => !open)}
          className="flex items-baseline gap-3 self-start text-xs tracking-[0.16em] text-muted uppercase hover:text-fg"
        >
          <span aria-hidden="true">{finishedOpen ? '▾' : '▸'}</span>
          <span>Finished</span>
          <span className="font-mono tabular-nums">{finished.length}</span>
        </button>
        {hideError !== null ? <p className="text-sm text-alert">{hideError}</p> : null}
        {finishedOpen ? (
          finished.length === 0 ? (
            <p className="px-1 text-sm text-muted">No finished work items.</p>
          ) : (
            <ul className="grid gap-2 sm:grid-cols-2 xl:grid-cols-3">
              {finished.map((item) => (
                <li key={item.id}>
                  <WorkItemRow
                    item={item}
                    compact
                    {...(onHideFinished === undefined
                      ? {}
                      : {
                          onHide: () => {
                            setHideError(null)
                            setPendingHide(item)
                          },
                        })}
                    hideBusy={hideBusy && pendingHide !== null}
                  />
                </li>
              ))}
            </ul>
          )
        ) : null}
      </section>

      {pendingHide !== null ? (
        <ConfirmDialog
          title="Hide work item"
          message="Hide this finished work item from the board? You can still open it by id."
          confirmLabel="Hide"
          busy={hideBusy}
          onConfirm={() => {
            if (onHideFinished === undefined) {
              setPendingHide(null)
              return
            }
            setHideBusy(true)
            void onHideFinished(pendingHide)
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

const useNow = (): number => {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1_000)
    return () => clearInterval(timer)
  }, [])
  return now
}

const accentClass = {
  attention: 'border-l-gate',
  alert: 'border-l-alert',
  quiet: 'border-l-transparent',
} as const

const countClass = {
  attention: 'text-gate',
  alert: 'text-alert',
  quiet: 'text-muted',
} as const

const CockpitSection = ({
  id,
  title,
  count,
  accent,
  children,
}: {
  readonly id: SectionId
  readonly title: string
  readonly count: number
  readonly accent: keyof typeof accentClass
  readonly children: ReactNode
}) => {
  const lit = accent !== 'quiet' && count > 0
  return (
    <section
      id={sectionDomId(id)}
      aria-label={title}
      className={`flex flex-col gap-3 border-l-2 pl-4 ${lit ? accentClass[accent] : accentClass.quiet}`}
    >
      <h2 className="flex items-baseline gap-3 text-xs tracking-[0.16em] text-muted uppercase">
        <span className={lit ? 'text-fg' : undefined}>{title}</span>
        <span className={`font-mono tabular-nums ${lit ? countClass[accent] : ''}`}>{count}</span>
      </h2>
      {children}
    </section>
  )
}

/** Primary line: the item's own subject when known, else its workflow name. */
const headline = (item: WorkItemSummary): string =>
  item.subtitle ?? item.title ?? 'Untitled work item'

const workflowName = (item: WorkItemSummary): string | null =>
  item.subtitle === null ? null : item.title

const AttentionRow = ({ item, now }: { readonly item: WorkItemSummary; readonly now: number }) => {
  const gate = item.waitingGates[0]
  const reviewId = gate?.workItemId ?? item.id
  const waited = formatElapsed(waitingSince(item), now)
  const trail = [
    workflowName(item),
    gate !== undefined && gate.workItemId !== item.id ? gate.workItemTitle : null,
  ].filter((part): part is string => part !== null)

  return (
    <div className="grid items-center gap-x-6 gap-y-2 border border-line bg-surface px-4 py-3 sm:grid-cols-[11rem_minmax(0,1fr)_auto]">
      <div className="flex flex-col gap-1">
        {item.waitingGates.length > 0 ? (
          item.waitingGates.map((entry) => (
            <span
              key={`${entry.workItemId}:${entry.gateNodeId}`}
              className="text-xs tracking-[0.14em] text-gate uppercase"
            >
              At gate · {entry.gateName}
            </span>
          ))
        ) : (
          <span className="text-xs tracking-[0.14em] text-rework uppercase">Worker hold</span>
        )}
      </div>
      <div className="flex min-w-0 flex-col gap-1">
        <span className="truncate text-base text-fg">{headline(item)}</span>
        <span className="flex flex-wrap items-center gap-x-2 text-sm text-muted">
          {trail.map((part, index) => (
            <span key={part} className="flex items-center gap-2">
              {index > 0 ? <span aria-hidden="true">›</span> : null}
              {part}
            </span>
          ))}
          {item.waitingGates.length === 0 && item.holderId !== null ? (
            <span>holder {item.holderId.slice(0, 8)}</span>
          ) : null}
          <NodeId id={item.id} />
        </span>
      </div>
      <div className="flex items-center gap-4">
        {waited === null ? null : (
          <span className="font-mono text-sm text-muted tabular-nums">waiting {waited}</span>
        )}
        <Link
          to="/work-items/$workItemId"
          params={{ workItemId: reviewId }}
          className="border border-gate px-4 py-2 text-xs tracking-[0.16em] text-gate uppercase no-underline hover:bg-gate/10"
        >
          Review
        </Link>
      </div>
    </div>
  )
}

const FailedRow = ({ item, now }: { readonly item: WorkItemSummary; readonly now: number }) => {
  const ago = formatElapsed(item.statusChangedAt, now)
  return (
    <div className="grid items-center gap-x-6 gap-y-1 border border-line bg-surface px-4 py-2.5 sm:grid-cols-[minmax(0,1fr)_auto]">
      <div className="flex min-w-0 items-baseline gap-3">
        <span aria-hidden="true" className="text-alert">
          ✕
        </span>
        <span className="truncate text-fg">{headline(item)}</span>
        {workflowName(item) === null ? null : (
          <span className="truncate text-sm text-muted">{workflowName(item)}</span>
        )}
      </div>
      <div className="flex items-center gap-4">
        {ago === null ? null : (
          <span className="font-mono text-sm text-muted tabular-nums">failed {ago} ago</span>
        )}
        <NodeId id={item.id} />
        <Link
          to="/work-items/$workItemId"
          params={{ workItemId: item.id }}
          className="border border-line px-3 py-1 text-xs tracking-[0.16em] text-fg uppercase no-underline hover:border-alert"
        >
          Open
        </Link>
      </div>
    </div>
  )
}

const UnderWayRow = ({ item, now }: { readonly item: WorkItemSummary; readonly now: number }) => {
  const elapsed = formatElapsed(item.statusChangedAt, now)
  const step =
    item.currentStep === null
      ? item.status
      : `step ${item.currentStep.index + 1}: ${item.currentStep.name}`
  return (
    <Link
      to="/work-items/$workItemId"
      params={{ workItemId: item.id }}
      className="grid items-center gap-x-6 border-b border-line/50 px-1 py-2 text-sm no-underline hover:bg-surface sm:grid-cols-[minmax(0,2fr)_minmax(0,1.5fr)_minmax(0,1.5fr)_auto_3rem]"
    >
      <span className="flex min-w-0 items-center gap-3">
        <span aria-hidden="true" className="size-2 shrink-0 animate-orchestraion-pulse bg-signal" />
        <span className="truncate text-fg">{headline(item)}</span>
      </span>
      <span className="truncate text-muted">{workflowName(item) ?? ''}</span>
      <span className="truncate text-signal-dim">{step}</span>
      <NodeId id={item.id} />
      <span className="text-right font-mono text-muted tabular-nums">{elapsed ?? ''}</span>
    </Link>
  )
}

const NotStartedChip = ({ item }: { readonly item: WorkItemSummary }) => (
  <Link
    to="/work-items/$workItemId"
    params={{ workItemId: item.id }}
    className="flex items-baseline gap-2 text-sm text-muted no-underline hover:text-fg"
  >
    <NodeId id={item.id} />
    {item.title === null && item.subtitle === null ? null : <span>{headline(item)}</span>}
  </Link>
)
