import {
  createContext,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react'
import { formatTime } from '../../status/freshness'
import {
  executionInputsFromIssued,
  executionOutputsFromProduced,
  type NodeExecutionFace,
  type NodeExecutionRow,
} from '../../workItems/nodeExecutions'
import { fetchRunsForWorkItem } from '../../workItems/runs'
import type { WorkItemRun } from '../../workItems/types'
import { useRunExecutionLog } from '../../workItems/useRunExecutionLog'
import type { WorkflowNode } from '../../workflows/types'
import { NodeId } from '../atoms/NodeId'
import { StatusMark } from '../atoms/StatusMark'
import { ExecutionLogBody, type ExecutionLogStyle } from './ExecutionLogBody'

type ExecutionLogStreamProps = {
  readonly nodeExecutions: readonly NodeExecutionRow[]
  readonly nodes: readonly WorkflowNode[]
  readonly focusedNodeId: string | null
  readonly focusRequest: number
  readonly root?: RootWorkItem | null
}

export type RootWorkItem = {
  readonly nodeId: string
  readonly nodeName: string
  readonly workItemId: string
  readonly data: unknown
}

type LogGroup = {
  readonly nodeId: string
  readonly nodeName: string
  readonly style: ExecutionLogStyle
  readonly outputPorts: readonly NamedPort[]
  readonly rows: readonly IssuedRow[]
}

type NamedPort = { readonly id: string; readonly name: string }

type IssuedRow = NodeExecutionRow & { readonly workItemId: string; readonly nodeId: string }

type WorkItemRuns =
  | { readonly kind: 'loading' }
  | { readonly kind: 'error'; readonly message: string }
  | { readonly kind: 'ready'; readonly runs: readonly WorkItemRun[] }

const OPEN_RUN_RETRY_MS = 2_000

type GroupState = {
  readonly focusedId: string | null
  readonly isCollapsed: (groupId: string) => boolean
  readonly toggle: (groupId: string) => void
}

const GroupStateContext = createContext<GroupState>({
  focusedId: null,
  isCollapsed: () => false,
  toggle: () => {},
})

export const ExecutionLogStream = ({
  nodeExecutions,
  nodes,
  focusedNodeId,
  focusRequest,
  root = null,
}: ExecutionLogStreamProps) => (
  <LogStreamPanel focusedId={focusedNodeId} focusRequest={focusRequest}>
    {root !== null ? <RootGroup root={root} /> : null}
    <NodeLogGroups nodeExecutions={nodeExecutions} nodes={nodes} />
  </LogStreamPanel>
)

export const LogStreamPanel = ({
  focusedId,
  focusRequest,
  children,
}: {
  readonly focusedId: string | null
  readonly focusRequest: number
  readonly children: ReactNode
}) => {
  const [collapsed, setCollapsed] = useState<ReadonlySet<string>>(() => new Set())
  const listRef = useRef<HTMLDivElement>(null)
  const stickRef = useRef(true)

  useEffect(() => {
    const list = listRef.current
    if (list === null) {
      return
    }
    const observer = new MutationObserver(() => {
      if (stickRef.current) {
        list.scrollTop = list.scrollHeight
      }
    })
    observer.observe(list, { childList: true, subtree: true, characterData: true })
    return () => {
      observer.disconnect()
    }
  }, [])

  useEffect(() => {
    const list = listRef.current
    if (focusedId === null || list === null) {
      return
    }
    const matches = [...list.querySelectorAll<HTMLElement>(`[data-log-group="${focusedId}"]`)]
    const groupIds = matches.map((element) => element.dataset.groupId ?? '')
    setCollapsed((current) => {
      if (!groupIds.some((groupId) => current.has(groupId))) {
        return current
      }
      const next = new Set(current)
      for (const groupId of groupIds) {
        next.delete(groupId)
      }
      return next
    })
    const target = matches[matches.length - 1]
    if (target) {
      stickRef.current = false
      list.scrollTop = target.offsetTop
    }
  }, [focusedId, focusRequest])

  const state = useMemo(
    (): GroupState => ({
      focusedId,
      isCollapsed: (groupId) => collapsed.has(groupId),
      toggle: (groupId) => {
        setCollapsed((current) => {
          const next = new Set(current)
          if (next.has(groupId)) {
            next.delete(groupId)
          } else {
            next.add(groupId)
          }
          return next
        })
      },
    }),
    [focusedId, collapsed],
  )

  return (
    <GroupStateContext.Provider value={state}>
      <section className="flex min-h-0 flex-1 flex-col" data-execution-log-stream>
        <h2 className="border-b border-line px-4 py-3 text-xs tracking-[0.16em] text-muted uppercase">
          Live logs
        </h2>
        <div
          ref={listRef}
          data-log-list
          className="relative flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto p-3"
          onScroll={(event) => {
            const target = event.currentTarget
            stickRef.current = target.scrollHeight - target.scrollTop - target.clientHeight < 16
          }}
        >
          {children}
        </div>
      </section>
    </GroupStateContext.Provider>
  )
}

export const RootGroup = ({ root }: { readonly root: RootWorkItem }) => (
  <GroupShell
    groupId={root.nodeId}
    focusId={root.nodeId}
    title={root.nodeName}
    subtitle="work item"
    status={<StatusMark tone="live" label="workflow root" />}
  >
    <NodeId id={root.workItemId} />
    <JsonSection label="Body" value={root.data} empty="No work item body recorded." />
  </GroupShell>
)

export const NodeLogGroups = ({
  nodeExecutions,
  nodes,
  idPrefix = '',
  titlePrefix = null,
}: {
  readonly nodeExecutions: readonly NodeExecutionRow[]
  readonly nodes: readonly WorkflowNode[]
  readonly idPrefix?: string
  readonly titlePrefix?: string | null
}) => {
  const groups = useMemo(() => buildGroups(nodeExecutions, nodes), [nodeExecutions, nodes])
  if (groups.length === 0) {
    return (
      <p className="px-2 py-3 text-sm text-muted">
        No harness or script nodes have been issued yet.
      </p>
    )
  }
  return (
    <>
      {groups.map((group) => (
        <LogGroupPanel
          key={group.nodeId}
          group={group}
          id={`${idPrefix}${group.nodeId}`}
          title={titlePrefix === null ? group.nodeName : `${titlePrefix} › ${group.nodeName}`}
        />
      ))}
    </>
  )
}

const LogGroupPanel = ({
  group,
  id,
  title,
}: {
  readonly group: LogGroup
  readonly id: string
  readonly title: string
}) => {
  const latest = group.rows[group.rows.length - 1]!
  return (
    <GroupShell
      groupId={id}
      focusId={id}
      title={title}
      subtitle={`${group.style}${group.rows.length > 1 ? ` · ${group.rows.length} work items` : ''}`}
      status={<StatusMark tone={toneForFace(latest.face)} label={latest.face} />}
    >
      {group.rows.map((row) => (
        <WorkItemLog
          key={row.workItemId}
          row={row}
          style={group.style}
          outputPorts={group.outputPorts}
          labelled={group.rows.length > 1}
        />
      ))}
    </GroupShell>
  )
}

export const GroupShell = ({
  groupId,
  focusId,
  title,
  subtitle,
  status,
  extraAttributes,
  children,
}: {
  readonly groupId: string
  readonly focusId: string
  readonly title: string
  readonly subtitle: string
  readonly status: ReactNode
  readonly extraAttributes?: Readonly<Record<`data-${string}`, string>>
  readonly children: ReactNode
}) => {
  const { focusedId, isCollapsed, toggle } = useContext(GroupStateContext)
  const collapsed = isCollapsed(groupId)
  const focused = focusedId === focusId
  const groupRef = useRef<HTMLDivElement>(null)
  const headerRef = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    const group = groupRef.current
    const header = headerRef.current
    if (group === null || header === null) {
      return
    }
    const sync = () => {
      group.style.setProperty('--log-header-h', `${header.offsetHeight}px`)
    }
    sync()
    if (typeof ResizeObserver === 'undefined') {
      return
    }
    const observer = new ResizeObserver(sync)
    observer.observe(header)
    return () => {
      observer.disconnect()
    }
  }, [])

  const onHeaderClick = () => {
    const group = groupRef.current
    toggle(groupId)
    if (collapsed || group === null) {
      return
    }
    requestAnimationFrame(() => {
      const list = group.closest<HTMLElement>('[data-log-list]')
      if (list !== null && list.scrollTop > group.offsetTop) {
        list.scrollTop = group.offsetTop
      }
    })
  }

  return (
    <div
      ref={groupRef}
      {...extraAttributes}
      data-log-group={focusId}
      data-group-id={groupId}
      className={`flex shrink-0 flex-col border bg-ink/40 ${focused ? 'border-signal' : 'border-line'}`}
    >
      <button
        ref={headerRef}
        type="button"
        aria-expanded={!collapsed}
        className="sticky -top-3 z-10 flex items-center justify-between gap-3 border-b border-line bg-[color-mix(in_oklch,var(--color-ink)_40%,var(--color-surface))] px-3 py-2 text-left"
        onClick={onHeaderClick}
      >
        <span className="min-w-0 flex flex-col">
          <span className="truncate text-sm text-fg">{title}</span>
          <span className="text-[10px] tracking-[0.14em] text-muted uppercase">{subtitle}</span>
        </span>
        <span className="flex shrink-0 items-center gap-3">
          {status}
          <span aria-hidden="true" className="text-xs text-muted">
            {collapsed ? '+' : '−'}
          </span>
        </span>
      </button>
      {collapsed ? null : (
        <div className="flex flex-col gap-4 px-3 py-3">{children}</div>
      )}
    </div>
  )
}

const WorkItemLog = ({
  row,
  style,
  outputPorts,
  labelled,
}: {
  readonly row: IssuedRow
  readonly style: ExecutionLogStyle
  readonly outputPorts: readonly NamedPort[]
  readonly labelled: boolean
}) => {
  const runs = useWorkItemRuns(row.workItemId, row.face)
  const latestRunId = runs.kind === 'ready' ? (pickRun(runs.runs)?.id ?? null) : null

  return (
    <div className="flex flex-col gap-3" data-log-work-item={row.workItemId}>
      {labelled ? <NodeId id={row.workItemId} /> : null}
      <JsonSection
        label="Inputs"
        value={executionInputsFromIssued(row.issuedInputs)}
        empty="No inputs recorded."
      />
      <div className="flex flex-col gap-2">
        <span className="text-[10px] tracking-[0.14em] text-muted uppercase">Runs</span>
        {runs.kind === 'loading' ? <p className="text-xs text-muted">Loading runs…</p> : null}
        {runs.kind === 'error' ? <p className="text-xs text-signal">{runs.message}</p> : null}
        {runs.kind === 'ready' && runs.runs.length === 0 ? (
          <p className="text-xs text-muted">Waiting for a run to start…</p>
        ) : null}
        {runs.kind === 'ready'
          ? [...runs.runs]
              .sort((left, right) => left.position - right.position)
              .map((run) => (
                <RunSection
                  key={run.id}
                  run={run}
                  latest={run.id === latestRunId}
                  active={run.outcome === null && isActiveFace(row.face)}
                  style={style}
                />
              ))
          : null}
      </div>
      {row.failureReason !== null ? (
        <p className="text-xs text-signal">{row.failureReason}</p>
      ) : null}
      <JsonSection
        label="Outputs"
        value={executionOutputsFromProduced(row.producedOutputs, outputPorts)}
        empty={isActiveFace(row.face) ? 'Outputs pending…' : 'No outputs recorded.'}
      />
    </div>
  )
}

export const JsonSection = ({
  label,
  value,
  empty,
}: {
  readonly label: string
  readonly value: unknown
  readonly empty: string
}) => (
  <div className="flex flex-col gap-1" data-log-section={label.toLowerCase()}>
    <span className="text-[10px] tracking-[0.14em] text-muted uppercase">{label}</span>
    {value === null || value === undefined ? (
      <p className="text-xs text-muted">{empty}</p>
    ) : (
      <pre className="whitespace-pre-wrap [overflow-wrap:anywhere] font-mono text-[11px] text-fg">
        {JSON.stringify(value, null, 2)}
      </pre>
    )}
  </div>
)

const RunSection = ({
  run,
  latest,
  active,
  style,
}: {
  readonly run: WorkItemRun
  readonly latest: boolean
  readonly active: boolean
  readonly style: ExecutionLogStyle
}) => {
  const [expanded, setExpanded] = useState(latest)

  useEffect(() => {
    if (latest) {
      setExpanded(true)
    }
  }, [latest])

  return (
    <article className="flex flex-col gap-2 border-t border-line pt-2" data-log-run={run.id}>
      <button
        type="button"
        aria-expanded={expanded}
        className="sticky top-[calc(var(--log-header-h,0px)-0.75rem)] z-[5] -mx-3 flex flex-wrap items-center justify-between gap-2 border-b border-line/60 bg-[color-mix(in_oklch,var(--color-ink)_40%,var(--color-surface))] px-3 py-1.5 text-left"
        onClick={() => {
          setExpanded((current) => !current)
        }}
      >
        <span className="flex flex-wrap items-center gap-2 text-[10px] tracking-[0.14em] text-muted uppercase">
          <span className="text-fg">run #{run.position}</span>
          <span>{run.id.slice(0, 8)}</span>
          <span>{formatTime(run.createdAt)}</span>
        </span>
        <span className="text-[10px] tracking-[0.14em] text-muted uppercase">
          {run.outcome ?? (active ? 'open' : '—')} {expanded ? '−' : '+'}
        </span>
      </button>
      {run.outcomeReason !== null ? (
        <p className="text-xs text-muted">{run.outcomeReason}</p>
      ) : null}
      {expanded ? <RunLog runId={run.id} active={active} style={style} /> : null}
    </article>
  )
}

const RunLog = ({
  runId,
  active,
  style,
}: {
  readonly runId: string
  readonly active: boolean
  readonly style: ExecutionLogStyle
}) => {
  const { buffers, status, error } = useRunExecutionLog(runId, active)
  return (
    <div className="flex flex-col gap-2">
      <span className="text-[10px] tracking-[0.14em] text-muted uppercase">logs · {status}</span>
      <ExecutionLogBody style={style} buffers={buffers} error={error} />
    </div>
  )
}

const useWorkItemRuns = (workItemId: string, face: NodeExecutionFace): WorkItemRuns => {
  const [state, setState] = useState<WorkItemRuns>({ kind: 'loading' })

  useEffect(() => {
    let cancelled = false
    let timer: ReturnType<typeof setTimeout> | undefined
    const active = isActiveFace(face)

    const load = () => {
      void fetchRunsForWorkItem(workItemId)
        .then((runs) => {
          if (cancelled) {
            return
          }
          setState((current) =>
            current.kind === 'ready' && sameRuns(current.runs, runs)
              ? current
              : { kind: 'ready', runs },
          )
          if (active && !runs.some((run) => run.outcome === null)) {
            timer = setTimeout(load, OPEN_RUN_RETRY_MS)
          }
        })
        .catch((err: unknown) => {
          if (!cancelled) {
            setState({
              kind: 'error',
              message: err instanceof Error ? err.message : 'Failed to load runs',
            })
          }
        })
    }

    load()
    return () => {
      cancelled = true
      if (timer !== undefined) {
        clearTimeout(timer)
      }
    }
  }, [workItemId, face])

  return state
}

const sameRuns = (left: readonly WorkItemRun[], right: readonly WorkItemRun[]): boolean =>
  left.length === right.length &&
  left.every(
    (run, index) => run.id === right[index]!.id && run.outcome === right[index]!.outcome,
  )

const pickRun = (runs: readonly WorkItemRun[]): WorkItemRun | null =>
  runs.find((run) => run.outcome === null) ??
  runs.reduce<WorkItemRun | null>(
    (best, candidate) => (best === null || candidate.position > best.position ? candidate : best),
    null,
  )

const buildGroups = (
  nodeExecutions: readonly NodeExecutionRow[],
  nodes: readonly WorkflowNode[],
): readonly LogGroup[] => {
  const groups = new Map<
    string,
    { nodeName: string; style: ExecutionLogStyle; outputPorts: NamedPort[]; rows: IssuedRow[] }
  >()
  for (const row of nodeExecutions) {
    if (row.workItemId === null || row.nodeId === null) {
      continue
    }
    const node = nodes.find((candidate) => candidate.id === row.nodeId)
    const style = styleFromNode(node)
    if (style === 'unknown') {
      continue
    }
    const existing = groups.get(row.nodeId)
    if (existing) {
      existing.rows.push(row as IssuedRow)
      continue
    }
    groups.set(row.nodeId, {
      nodeName: row.nodeName ?? node?.name ?? 'node',
      style,
      outputPorts: (node?.outputs ?? []).map((port) => ({ id: port.id, name: port.name })),
      rows: [row as IssuedRow],
    })
  }
  return [...groups.entries()].map(([nodeId, group]) => ({ nodeId, ...group }))
}

const styleFromNode = (node: WorkflowNode | undefined): ExecutionLogStyle => {
  const style = node?.definition?.style
  if (style === 'harness' || style === 'script') {
    return style
  }
  return 'unknown'
}

const isActiveFace = (face: NodeExecutionFace): boolean =>
  face === 'running' || face === 'claimed' || face === 'executing'

const toneForFace = (face: NodeExecutionFace) => {
  switch (face) {
    case 'pending':
    case 'waiting':
      return 'stale' as const
    case 'claimed':
    case 'running':
    case 'executing':
    case 'succeeded':
      return 'live' as const
    case 'needs-attention':
    case 'failed':
    case 'canceled':
      return 'quiet' as const
  }
}
