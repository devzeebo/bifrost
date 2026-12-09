import type { WorkflowSourceInput } from '../../workflows/types'
import { useRepositoryLibrary } from '../../projects/useRepositoryLibrary'
import { RepositorySelect } from './RepositorySelect'

export type WorkflowSourceDraft = {
  /** A registered repository id, or an empty string to type a custom URL. */
  readonly repositoryId: string
  readonly repository: string
  readonly subpath: string
  readonly ref: string
}

export const emptySourceDraft: WorkflowSourceDraft = {
  repositoryId: '',
  repository: '',
  subpath: '',
  ref: '',
}

/**
 * Returns the trimmed source, or an error message when a required part is missing. A registered
 * repository only needs a subpath: the server fills in its URL and default branch.
 */
export const parseSourceDraft = (
  draft: WorkflowSourceDraft,
): { readonly source: WorkflowSourceInput } | { readonly error: string } => {
  const ref = draft.ref.trim()
  const subpath = draft.subpath.trim()
  if (draft.repositoryId !== '') {
    return {
      source: {
        repositoryId: draft.repositoryId,
        subpath,
        ...(ref === '' ? {} : { ref }),
      },
    }
  }
  const repository = draft.repository.trim()
  if (repository === '') {
    return { error: 'Repository is required.' }
  }
  if (ref === '') {
    return { error: 'Branch or tag is required.' }
  }
  return { source: { repository, subpath, ref } }
}

type WorkflowSourceFieldsProps = {
  readonly value: WorkflowSourceDraft
  readonly disabled: boolean
  readonly onChange: (value: WorkflowSourceDraft) => void
}

/**
 * The repository | subpath | ref tuple that locates a workflow in git. The repository is either a
 * registered one (picked from Projects) or a typed URL. There are no defaults for a typed URL.
 */
export const WorkflowSourceFields = ({ value, disabled, onChange }: WorkflowSourceFieldsProps) => {
  const { state } = useRepositoryLibrary()
  const registered = state.status === 'ready' ? state.value : []
  const hasPicker = registered.length > 0
  const selected = hasPicker
    ? registered.find((repository) => repository.id === value.repositoryId)
    : undefined

  return (
    <div className="flex flex-col gap-3">
      {state.status === 'loading' ? (
        <p className="text-sm text-muted">Loading repositories…</p>
      ) : null}
      {state.status === 'error' ? <p className="text-sm text-signal">{state.message}</p> : null}
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-[2fr_2fr_1fr]">
        {hasPicker ? (
          <div className="flex flex-col gap-2">
            <RepositorySelect
              label="Repository"
              repositories={registered}
              value={selected?.id ?? ''}
              placeholder="Custom URL"
              disabled={disabled}
              onChange={(repositoryId) => onChange({ ...value, repositoryId })}
            />
            {selected ? (
              <span className="truncate font-mono text-sm text-muted">{selected.url}</span>
            ) : (
              <Field
                label="URL"
                value={value.repository}
                disabled={disabled}
                onChange={(repository) => onChange({ ...value, repository })}
              />
            )}
          </div>
        ) : (
          <Field
            label="Repository"
            value={value.repository}
            disabled={disabled}
            onChange={(repository) => onChange({ ...value, repository })}
          />
        )}
        <Field
          label="Subpath"
          value={value.subpath}
          disabled={disabled}
          onChange={(subpath) => onChange({ ...value, subpath })}
        />
        <Field
          label={selected ? 'Branch or tag (optional)' : 'Branch or tag'}
          value={value.ref}
          placeholder={selected?.defaultBranch}
          disabled={disabled}
          onChange={(ref) => onChange({ ...value, ref })}
        />
      </div>
    </div>
  )
}

type FieldProps = {
  readonly label: string
  readonly value: string
  readonly placeholder?: string | undefined
  readonly disabled: boolean
  readonly onChange: (value: string) => void
}

const Field = ({ label, value, placeholder, disabled, onChange }: FieldProps) => (
  <label className="flex flex-col gap-2">
    <span className="text-xs tracking-[0.16em] text-muted uppercase">{label}</span>
    <input
      value={value}
      placeholder={placeholder}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
      className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
    />
  </label>
)
