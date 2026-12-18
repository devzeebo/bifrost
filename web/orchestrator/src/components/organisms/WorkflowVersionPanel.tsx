import type { DrawingApi } from '../../workflows/api'
import { useWorkflowVersions } from '../../workflows/useWorkflowVersions'
import type { WorkflowSource } from '../../workflows/types'

type WorkflowVersionPanelProps = {
  readonly workflowId: string
  /** Changes whenever the workflow was saved, so the history reloads. */
  readonly reloadKey: unknown
  readonly api?: DrawingApi
}

export const formatSource = (source: WorkflowSource): string =>
  `${source.repository} · ${source.subpath === '' ? '/' : source.subpath} @ ${source.ref}`

export const WorkflowVersionPanel = ({ workflowId, reloadKey, api }: WorkflowVersionPanelProps) => {
  const { state, publish, sync } = useWorkflowVersions(workflowId, reloadKey, api)

  if (state.status === 'loading') {
    return <p className="px-4 py-3 text-sm text-muted">Loading versions…</p>
  }
  if (state.status === 'error') {
    return <p className="px-4 py-3 text-sm text-signal">{state.message}</p>
  }

  const { versions, busy, actionError } = state
  return (
    <div className="flex flex-col gap-3 px-4 py-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="min-w-0 truncate font-mono text-xs text-muted" title={formatSource(versions.source)}>
          {formatSource(versions.source)}
        </p>
        <button
          type="button"
          disabled={busy}
          onClick={() => void sync()}
          className="border border-line px-3 py-1 text-xs tracking-[0.12em] text-fg uppercase disabled:opacity-50"
        >
          Sync from repository
        </button>
      </div>
      {actionError ? <p className="text-sm text-signal">{actionError}</p> : null}
      {versions.items.length === 0 ? (
        <p className="text-sm text-muted">No versions recorded.</p>
      ) : (
        <ul className="flex flex-col border border-line">
          {versions.items.map((item) => (
            <li
              key={item.versionId}
              className="flex items-center justify-between gap-3 border-b border-line px-3 py-2 last:border-b-0"
            >
              <div className="flex min-w-0 flex-col gap-0.5">
                <p className="flex items-center gap-2 text-sm text-fg">
                  <span>v{item.version}</span>
                  <span className="font-mono text-xs text-muted">{item.commitSha.slice(0, 8)}</span>
                  {item.isPublished ? (
                    <span className="border border-signal-dim px-1.5 text-[0.65rem] tracking-[0.12em] text-signal uppercase">
                      Published
                    </span>
                  ) : (
                    <span className="border border-line px-1.5 text-[0.65rem] tracking-[0.12em] text-muted uppercase">
                      Unpublished
                    </span>
                  )}
                  {item.isHead ? (
                    <span className="text-[0.65rem] tracking-[0.12em] text-muted uppercase">Head</span>
                  ) : null}
                </p>
                <p className="truncate text-xs text-muted">
                  {item.message} · {item.author} · {new Date(item.committedAt).toLocaleString()}
                </p>
              </div>
              {item.isPublished ? null : (
                <button
                  type="button"
                  disabled={busy}
                  onClick={() => void publish(item.versionId)}
                  className="shrink-0 border border-signal-dim px-3 py-1 text-xs tracking-[0.12em] text-signal uppercase disabled:opacity-50"
                >
                  Publish
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
