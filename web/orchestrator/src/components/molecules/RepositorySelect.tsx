import type { RepositorySummary } from '../../projects/types'

type RepositorySelectProps = {
  readonly label: string
  readonly repositories: readonly RepositorySummary[]
  /** The selected repository id, or an empty string for the placeholder option. */
  readonly value: string
  readonly placeholder: string
  readonly disabled?: boolean
  readonly onChange: (repositoryId: string) => void
}

/** Select of registered repositories showing name and URL. */
export const RepositorySelect = ({
  label,
  repositories,
  value,
  placeholder,
  disabled = false,
  onChange,
}: RepositorySelectProps) => (
  <label className="flex flex-col gap-2">
    <span className="text-xs tracking-[0.16em] text-muted uppercase">{label}</span>
    <select
      value={value}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
      className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
    >
      <option value="">{placeholder}</option>
      {repositories.map((repository) => (
        <option key={repository.id} value={repository.id}>
          {repository.name} · {repository.url}
        </option>
      ))}
    </select>
  </label>
)
