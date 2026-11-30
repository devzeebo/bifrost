import { useEffect, useRef, useState, type ReactNode } from 'react'
import { formatTime } from '../../status/freshness'
import { fetchRun } from '../../workItems/runs'
import type { RunExecutionLogs, WorkItemRun, WorkItemRunDetail } from '../../workItems/types'
import { NodeId } from '../atoms/NodeId'
import { Fact } from '../molecules/Fact'

type RunListProps = {
  readonly runs: readonly WorkItemRun[]
  readonly inputs?: unknown
  readonly outputs?: unknown
  readonly autoExpandLatest?: boolean
}

type RunDetailState =
  | { readonly kind: 'idle' }
  | { readonly kind: 'loading' }
  | { readonly kind: 'error'; readonly message: string }
  | { readonly kind: 'ready'; readonly detail: WorkItemRunDetail }

export const RunList = ({
  runs,
  inputs = null,
  outputs = null,
  autoExpandLatest = false,
}: RunListProps) => {
  const latestRunId =
    autoExpandLatest && runs.length > 0
      ? runs.reduce((latest, candidate) =>
          candidate.position >= latest.position ? candidate : latest,
        ).id
      : null

  return (
    <section className="flex flex-col gap-3">
      <h2 className="text-xs tracking-[0.16em] text-muted uppercase">Runs</h2>
      {runs.length === 0 ? (
        <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">
          No runs for this work item.
        </p>
      ) : (
        <ul className="flex flex-col gap-3">
          {runs.map((run) => (
            <li key={run.id}>
              <RunRow
                run={run}
                inputs={inputs}
                outputs={outputs}
                defaultExpanded={run.id === latestRunId}
              />
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

const RunRow = ({
  run,
  inputs,
  outputs,
  defaultExpanded = false,
}: {
  readonly run: WorkItemRun
  readonly inputs: unknown
  readonly outputs: unknown
  readonly defaultExpanded?: boolean
}) => {
  const [expanded, setExpanded] = useState(defaultExpanded)
  const [detail, setDetail] = useState<RunDetailState>({ kind: 'idle' })
  const loadedRef = useRef(false)

  useEffect(() => {
    if (!expanded || loadedRef.current) {
      return
    }
    let cancelled = false
    setDetail({ kind: 'loading' })
    void fetchRun(run.id)
      .then((loaded) => {
        if (!cancelled) {
          loadedRef.current = true
          setDetail({ kind: 'ready', detail: loaded })
        }
      })
      .catch((error: unknown) => {
        if (!cancelled) {
          setDetail({
            kind: 'error',
            message: error instanceof Error ? error.message : 'Failed to load run details',
          })
        }
      })
    return () => {
      cancelled = true
    }
  }, [expanded, run.id])

  const toggle = () => {
    setExpanded((prev) => !prev)
  }

  return (
    <article className="border border-line bg-surface px-5 py-4">
      <div className="grid items-center gap-4 sm:grid-cols-[minmax(0,1fr)_auto]">
        <div className="flex flex-wrap items-center gap-3">
          <NodeId id={run.id} />
          <span className="text-sm text-muted">#{run.position}</span>
          <button
            type="button"
            className="text-sm text-fg underline"
            onClick={() => {
              toggle()
            }}
          >
            {expanded ? 'Hide details' : 'Show details'}
          </button>
        </div>
        <div className="flex flex-wrap gap-6">
          <Fact label="Created" value={formatTime(run.createdAt)} />
          <Fact label="Outcome" value={run.outcome ?? '—'} />
        </div>
      </div>
      {run.outcomeReason !== null ? (
        <p className="mt-3 text-sm text-muted">{run.outcomeReason}</p>
      ) : null}
      {expanded ? <RunDetailPanels state={detail} inputs={inputs} outputs={outputs} /> : null}
    </article>
  )
}

const RunDetailPanels = ({
  state,
  inputs,
  outputs,
}: {
  readonly state: RunDetailState
  readonly inputs: unknown
  readonly outputs: unknown
}) => {
  if (state.kind === 'idle' || state.kind === 'loading') {
    return <p className="mt-4 text-sm text-muted">Loading run details…</p>
  }
  if (state.kind === 'error') {
    return <p className="mt-4 text-sm text-muted">{state.message}</p>
  }

  return (
    <div className="mt-4 grid gap-3 lg:grid-cols-3">
      <DetailPanel label="Inputs">
        <JsonPanel value={inputs} empty="No inputs recorded for this run." />
      </DetailPanel>
      <DetailPanel label="Logs">
        <LogsBody execution={state.detail.execution} />
      </DetailPanel>
      <DetailPanel label="Outputs">
        <JsonPanel value={outputs} empty="No outputs recorded for this run." />
      </DetailPanel>
    </div>
  )
}

const DetailPanel = ({
  label,
  children,
}: {
  readonly label: string
  readonly children: ReactNode
}) => (
  <div className="flex min-w-0 flex-col gap-2 border border-line bg-ink/40 px-3 py-3">
    <span className="text-xs tracking-[0.16em] text-muted uppercase">{label}</span>
    <div className="min-h-0 min-w-0 flex-1">{children}</div>
  </div>
)

const JsonPanel = ({ value, empty }: { readonly value: unknown; readonly empty: string }) => {
  if (value === null || value === undefined) {
    return <p className="text-sm text-muted">{empty}</p>
  }
  return (
    <pre className="overflow-x-auto whitespace-pre-wrap text-xs text-fg">
      {JSON.stringify(value, null, 2)}
    </pre>
  )
}

const LogsBody = ({ execution }: { readonly execution: RunExecutionLogs | null }) => {
  if (execution === null || !hasAnyLogs(execution)) {
    return <p className="text-sm text-muted">No logs recorded for this run.</p>
  }

  return (
    <div className="flex flex-col gap-3">
      {execution.stdout.length > 0 ? <LogBlock label="Stdout" text={execution.stdout} /> : null}
      {execution.stderr.length > 0 ? <LogBlock label="Stderr" text={execution.stderr} /> : null}
      {execution.transcript !== null && execution.transcript.length > 0 ? (
        <TranscriptBlock
          text={execution.transcript}
          truncated={execution.transcriptTruncated}
        />
      ) : null}
    </div>
  )
}

const hasAnyLogs = (execution: RunExecutionLogs): boolean =>
  execution.stdout.length > 0 ||
  execution.stderr.length > 0 ||
  (execution.transcript !== null && execution.transcript.length > 0)

const LogBlock = ({ label, text }: { readonly label: string; readonly text: string }) => (
  <div className="flex flex-col gap-2">
    <span className="text-xs tracking-[0.12em] text-muted uppercase">{label}</span>
    <pre className="overflow-x-auto whitespace-pre-wrap text-xs text-fg">{text}</pre>
  </div>
)

type TranscriptLine = {
  readonly role: string
  readonly text: string
}

const TranscriptBlock = ({
  text,
  truncated,
}: {
  readonly text: string
  readonly truncated: boolean
}) => {
  const lines = parseTranscriptLines(text)
  return (
    <div className="flex flex-col gap-2">
      <span className="text-xs tracking-[0.12em] text-muted uppercase">Transcript</span>
      {truncated ? <p className="text-xs text-muted">Transcript truncated for display.</p> : null}
      {lines !== null ? (
        <div className="flex flex-col gap-2">
          {lines.map((line, index) => (
            <div key={`${line.role}-${index}`} className="border border-line px-3 py-2">
              <p className="text-xs tracking-[0.12em] text-muted uppercase">{line.role}</p>
              <p className="whitespace-pre-wrap text-sm text-fg">{line.text}</p>
            </div>
          ))}
        </div>
      ) : (
        <pre className="overflow-x-auto whitespace-pre-wrap text-xs text-fg">{text}</pre>
      )}
    </div>
  )
}

const parseTranscriptLines = (text: string): readonly TranscriptLine[] | null => {
  const lines: TranscriptLine[] = []
  for (const raw of text.split('\n')) {
    const trimmed = raw.trim()
    if (trimmed.length === 0) {
      continue
    }
    let parsed: unknown
    try {
      parsed = JSON.parse(trimmed) as unknown
    } catch {
      return null
    }
    if (typeof parsed !== 'object' || parsed === null || Array.isArray(parsed)) {
      return null
    }
    const record = parsed as Record<string, unknown>
    const role =
      typeof record['role'] === 'string'
        ? record['role']
        : typeof record['type'] === 'string'
          ? record['type']
          : 'event'
    const content = record['content'] ?? record['text'] ?? record['message']
    const contentText =
      typeof content === 'string'
        ? content
        : content === undefined
          ? JSON.stringify(record, null, 2)
          : JSON.stringify(content, null, 2)
    lines.push({ role, text: contentText })
  }
  return lines.length > 0 ? lines : null
}
