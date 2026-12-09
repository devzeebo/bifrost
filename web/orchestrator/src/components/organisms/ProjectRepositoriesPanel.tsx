import { useState } from 'react'
import type { RepositorySummary } from '../../projects/types'
import { RepositorySelect } from '../molecules/RepositorySelect'

type ProjectRepositoriesPanelProps = {
  /** Every registered repository. */
  readonly repositories: readonly RepositorySummary[]
  readonly linkedIds: readonly string[]
  readonly readOnly: boolean
  readonly onLink: (repositoryId: string) => Promise<void>
  readonly onUnlink: (repositoryId: string) => Promise<void>
}

export const ProjectRepositoriesPanel = ({
  repositories,
  linkedIds,
  readOnly,
  onLink,
  onUnlink,
}: ProjectRepositoriesPanelProps) => {
  const [selected, setSelected] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const linked = linkedIds.map(
    (id) => repositories.find((repository) => repository.id === id) ?? null,
  )
  const available = repositories.filter((repository) => !linkedIds.includes(repository.id))

  const run = async (action: () => Promise<void>) => {
    setError(null)
    setBusy(true)
    try {
      await action()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not update repositories')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="flex flex-col gap-4">
      <h2 className="text-lg font-medium text-fg">Repositories</h2>
      {linkedIds.length === 0 ? (
        <p className="border border-line bg-surface px-5 py-4 text-sm text-muted">
          No repositories linked.
        </p>
      ) : (
        <ul className="flex flex-col border border-line">
          {linked.map((repository, index) => {
            const id = linkedIds[index] as string
            return (
              <li
                key={id}
                className="flex items-center justify-between gap-4 border-b border-line px-5 py-3 last:border-b-0"
              >
                <span className="flex min-w-0 flex-col gap-0.5">
                  <span className="text-fg">{repository?.name ?? id}</span>
                  {repository ? (
                    <span className="truncate font-mono text-xs text-muted">{repository.url}</span>
                  ) : null}
                </span>
                <button
                  type="button"
                  disabled={readOnly || busy}
                  onClick={() => void run(() => onUnlink(id))}
                  className="border border-line px-3 py-1 text-xs tracking-[0.12em] text-signal uppercase disabled:opacity-50"
                >
                  Unlink
                </button>
              </li>
            )
          })}
        </ul>
      )}
      {readOnly ? null : (
        <div className="flex items-end gap-3">
          <div className="min-w-0 flex-1">
            <RepositorySelect
              label="Link a repository"
              repositories={available}
              value={selected}
              placeholder={available.length === 0 ? 'No unlinked repositories' : 'Choose a repository'}
              disabled={busy || available.length === 0}
              onChange={setSelected}
            />
          </div>
          <button
            type="button"
            disabled={busy || selected === ''}
            onClick={() =>
              void run(async () => {
                await onLink(selected)
                setSelected('')
              })
            }
            className="h-10 border border-signal-dim px-4 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
          >
            Link
          </button>
        </div>
      )}
      {error ? <p className="text-sm text-signal">{error}</p> : null}
    </section>
  )
}
