import type { WorkflowSource } from '../../workflows/types'

export type WorkflowSourceDraft = {
  readonly repository: string
  readonly subpath: string
  readonly ref: string
}

export const emptySourceDraft: WorkflowSourceDraft = { repository: '', subpath: '', ref: '' }

/** Returns the trimmed source, or an error message when a required part is missing. */
export const parseSourceDraft = (
  draft: WorkflowSourceDraft,
): { readonly source: WorkflowSource } | { readonly error: string } => {
  const repository = draft.repository.trim()
  const ref = draft.ref.trim()
  if (repository === '') {
    return { error: 'Repository is required.' }
  }
  if (ref === '') {
    return { error: 'Branch or tag is required.' }
  }
  return { source: { repository, subpath: draft.subpath.trim(), ref } }
}

type WorkflowSourceFieldsProps = {
  readonly value: WorkflowSourceDraft
  readonly disabled: boolean
  readonly onChange: (value: WorkflowSourceDraft) => void
}

/** The repository | subpath | ref tuple that locates a workflow in git. There are no defaults. */
export const WorkflowSourceFields = ({ value, disabled, onChange }: WorkflowSourceFieldsProps) => (
  <div className="grid grid-cols-1 gap-3 sm:grid-cols-[2fr_2fr_1fr]">
    <Field
      label="Repository"
      value={value.repository}
      disabled={disabled}
      onChange={(repository) => onChange({ ...value, repository })}
    />
    <Field
      label="Subpath"
      value={value.subpath}
      disabled={disabled}
      onChange={(subpath) => onChange({ ...value, subpath })}
    />
    <Field
      label="Branch or tag"
      value={value.ref}
      disabled={disabled}
      onChange={(ref) => onChange({ ...value, ref })}
    />
  </div>
)

type FieldProps = {
  readonly label: string
  readonly value: string
  readonly disabled: boolean
  readonly onChange: (value: string) => void
}

const Field = ({ label, value, disabled, onChange }: FieldProps) => (
  <label className="flex flex-col gap-2">
    <span className="text-xs tracking-[0.16em] text-muted uppercase">{label}</span>
    <input
      value={value}
      disabled={disabled}
      onChange={(event) => onChange(event.target.value)}
      className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
    />
  </label>
)
