import type { ReactNode } from 'react'
import type { TypeNode } from '@orchestraion/type-schema'
import { useRepositoryLibrary } from '../../projects/useRepositoryLibrary'
import {
  defaultValue,
  humanizeLabel,
  itemLabel,
  pathOf,
  resolveShape,
  type FormValue,
  type LiteralValue,
} from '../../workItems/inputForm'
import { RepositorySelect } from './RepositorySelect'

/**
 * The slice of a TanStack Form field these inputs use. Field names are runtime paths derived from
 * the workflow's input schema, so they cannot be checked against a static form data type; the form
 * is narrowed to this shape once, where it is created.
 */
export type SchemaFieldApi = {
  readonly state: {
    readonly value: unknown
    readonly meta: { readonly errors: readonly unknown[] }
  }
  readonly handleChange: (value: FormValue) => void
  readonly handleBlur: () => void
  readonly pushValue: (value: FormValue) => void
  readonly removeValue: (index: number) => void
}

export type SchemaForm = {
  readonly Field: (props: {
    readonly name: string
    readonly mode?: 'array'
    readonly children: (field: SchemaFieldApi) => ReactNode
  }) => ReactNode
}

type SchemaFieldProps = {
  readonly form: SchemaForm
  /** TanStack Form path of this value, e.g. `input.address.street`. */
  readonly name: string
  readonly label: string
  readonly type: TypeNode
  readonly required?: boolean
  readonly disabled?: boolean
  /** The root field renders without its own border. */
  readonly root?: boolean
}

const inputClass =
  'border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50'
const labelClass = 'text-xs tracking-[0.16em] text-muted uppercase'
const smallButtonClass =
  'border border-line px-3 py-1 text-xs tracking-[0.16em] text-muted uppercase disabled:opacity-50'

const literalLabel = (value: LiteralValue): string =>
  typeof value === 'string' ? value : String(value)

const labelText = (label: string, required: boolean): string => (required ? `${label} *` : label)

const asText = (value: unknown): string => (typeof value === 'string' ? value : '')

const FieldError = ({ field }: { readonly field: SchemaFieldApi }) => {
  const message = field.state.meta.errors.find((error) => typeof error === 'string')
  return typeof message === 'string' ? (
    <p role="alert" className="text-xs text-signal">
      {message}
    </p>
  ) : null
}

export const SchemaField = ({
  form,
  name,
  label,
  type,
  required = true,
  disabled = false,
  root = false,
}: SchemaFieldProps) => {
  const shape = resolveShape(type)
  const text = labelText(label, required)

  switch (shape.shape) {
    case 'text':
      return (
        <form.Field name={name}>
          {(field) => (
            <div className="flex flex-col gap-1">
              <label className="flex flex-col gap-2">
                <span className={labelClass}>{text}</span>
                <input
                  type={shape.numeric ? 'number' : 'text'}
                  step={shape.numeric ? 'any' : undefined}
                  value={asText(field.state.value)}
                  disabled={disabled}
                  onBlur={field.handleBlur}
                  onChange={(event) => field.handleChange(event.target.value)}
                  className={inputClass}
                />
              </label>
              <FieldError field={field} />
            </div>
          )}
        </form.Field>
      )

    case 'bool':
      return (
        <form.Field name={name}>
          {(field) =>
            required ? (
              <label className="flex items-center gap-3">
                <input
                  type="checkbox"
                  checked={field.state.value === true}
                  disabled={disabled}
                  onChange={(event) => field.handleChange(event.target.checked)}
                />
                <span className={labelClass}>{text}</span>
              </label>
            ) : (
              <label className="flex flex-col gap-2">
                <span className={labelClass}>{text}</span>
                <select
                  value={asText(field.state.value)}
                  disabled={disabled}
                  onChange={(event) => field.handleChange(event.target.value)}
                  className={inputClass}
                >
                  <option value="" />
                  <option value="true">true</option>
                  <option value="false">false</option>
                </select>
              </label>
            )
          }
        </form.Field>
      )

    case 'repository':
      return (
        <form.Field name={name}>
          {(field) => (
            <RepositorySchemaField
              label={text}
              value={asText(field.state.value)}
              disabled={disabled}
              onBlur={field.handleBlur}
              onChange={(repositoryId) => field.handleChange(repositoryId)}
              error={<FieldError field={field} />}
            />
          )}
        </form.Field>
      )

    case 'choice':
      return (
        <form.Field name={name}>
          {(field) => (
            <div className="flex flex-col gap-1">
              <label className="flex flex-col gap-2">
                <span className={labelClass}>{text}</span>
                <select
                  value={asText(field.state.value)}
                  disabled={disabled}
                  onBlur={field.handleBlur}
                  onChange={(event) => field.handleChange(event.target.value)}
                  className={inputClass}
                >
                  <option value="" />
                  {shape.options.map((option, index) => (
                    <option key={index} value={String(index)}>
                      {literalLabel(option)}
                    </option>
                  ))}
                </select>
              </label>
              <FieldError field={field} />
            </div>
          )}
        </form.Field>
      )

    case 'object': {
      const fields = shape.properties.map((property) => (
        <SchemaField
          key={property.name}
          form={form}
          name={pathOf.child(name, property.name)}
          label={humanizeLabel(property.name)}
          type={property.type}
          required={!property.optional}
          disabled={disabled}
        />
      ))
      if (root) {
        return <div className="flex flex-col gap-4">{fields}</div>
      }
      return (
        <fieldset className="flex flex-col gap-4 border border-line px-3 py-3">
          <legend className={`${labelClass} px-1`}>{text}</legend>
          {fields}
        </fieldset>
      )
    }

    case 'array':
      return (
        <form.Field name={name} mode="array">
          {(field) => {
            const items = Array.isArray(field.state.value) ? (field.state.value as unknown[]) : []
            return (
              <fieldset className="flex flex-col gap-3 border border-line px-3 py-3">
                <legend className={`${labelClass} px-1`}>{text}</legend>
                {items.map((_, index) => (
                  <div key={index} className="flex items-start gap-2">
                    <div className="flex-1">
                      <SchemaField
                        form={form}
                        name={pathOf.item(name, index)}
                        label={itemLabel(label, index)}
                        type={shape.element}
                        disabled={disabled}
                      />
                    </div>
                    <button
                      type="button"
                      disabled={disabled}
                      aria-label={`Remove ${itemLabel(label, index)}`}
                      onClick={() => field.removeValue(index)}
                      className={smallButtonClass}
                    >
                      Remove
                    </button>
                  </div>
                ))}
                <div>
                  <button
                    type="button"
                    disabled={disabled}
                    aria-label={`Add ${label}`}
                    onClick={() => field.pushValue(defaultValue(shape.element))}
                    className={smallButtonClass}
                  >
                    Add
                  </button>
                </div>
              </fieldset>
            )
          }}
        </form.Field>
      )

    case 'nullable':
      return (
        <form.Field name={pathOf.child(name, 'isNull')}>
          {(nullField) => (
            <div className="flex flex-col gap-2">
              <label className="flex items-center gap-2">
                <input
                  type="checkbox"
                  checked={nullField.state.value === true}
                  disabled={disabled}
                  aria-label={`${label} is null`}
                  onChange={(event) => nullField.handleChange(event.target.checked)}
                />
                <span className="text-xs text-muted">Null</span>
              </label>
              {nullField.state.value === true ? null : (
                <SchemaField
                  form={form}
                  name={pathOf.child(name, 'value')}
                  label={label}
                  type={shape.inner}
                  required={required}
                  disabled={disabled}
                />
              )}
            </div>
          )}
        </form.Field>
      )

    case 'json':
      return (
        <form.Field name={name}>
          {(field) => (
            <div className="flex flex-col gap-1">
              <label className="flex flex-col gap-2">
                <span className={labelClass}>{root ? text : `${text} (JSON)`}</span>
                <textarea
                  value={asText(field.state.value)}
                  disabled={disabled}
                  onBlur={field.handleBlur}
                  onChange={(event) => field.handleChange(event.target.value)}
                  rows={root ? 8 : 3}
                  spellCheck={false}
                  className={`${inputClass} font-mono text-xs`}
                />
              </label>
              <FieldError field={field} />
            </div>
          )}
        </form.Field>
      )
  }
}

type RepositorySchemaFieldProps = {
  readonly label: string
  readonly value: string
  readonly disabled: boolean
  readonly onBlur: () => void
  readonly onChange: (repositoryId: string) => void
  readonly error: ReactNode
}

const RepositorySchemaField = ({
  label,
  value,
  disabled,
  onBlur,
  onChange,
  error,
}: RepositorySchemaFieldProps) => {
  const { state } = useRepositoryLibrary()
  const repositories = state.status === 'ready' ? state.value : []

  return (
    <div className="flex flex-col gap-1" onBlur={onBlur}>
      {state.status === 'loading' ? (
        <p className="text-sm text-muted">Loading repositories…</p>
      ) : null}
      {state.status === 'error' ? <p className="text-sm text-signal">{state.message}</p> : null}
      <RepositorySelect
        label={label}
        repositories={repositories}
        value={value}
        placeholder="Select repository"
        disabled={disabled || state.status === 'loading'}
        onChange={onChange}
      />
      {error}
    </div>
  )
}
