import { useEffect, useState } from 'react'
import { revalidateLogic, useForm } from '@tanstack/react-form'
import type { TypeNode } from '@orchestraion/type-schema'
import { delegateWorkflowApi } from '../../delegateWorkflows/api'
import { workflowApi } from '../../workflows/api'
import type { WorkflowSummary } from '../../workflows/types'
import {
  defaultValues,
  readInputType,
  toPayload,
  validateInput,
  type InputFormValues,
} from '../../workItems/inputForm'
import { submitWorkflowWorkItem } from '../../workItems/submitWorkflowWorkItem'
import { SchemaField, type SchemaForm } from '../molecules/SchemaField'

type CreateWorkflowWorkItemFormProps = {
  readonly onCancel: () => void
  readonly onSubmitted: (workItemId: string) => void
}

type FormActionsProps = {
  readonly canSubmit: boolean
  readonly submitting: boolean
  readonly onCancel: () => void
}

const FormActions = ({ canSubmit, submitting, onCancel }: FormActionsProps) => (
  <div className="flex flex-wrap gap-3">
    <button
      type="submit"
      disabled={!canSubmit || submitting}
      className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
    >
      {submitting ? 'Submitting…' : 'Submit'}
    </button>
    <button
      type="button"
      disabled={submitting}
      onClick={onCancel}
      className="border border-line px-4 py-2 text-xs tracking-[0.16em] text-muted uppercase disabled:opacity-50"
    >
      Cancel
    </button>
  </div>
)

type RunnableKind = 'workflow' | 'delegate-workflow'

type Runnable = WorkflowSummary & { readonly kind: RunnableKind }

const runnableKey = (kind: RunnableKind, id: string): string => `${kind}:${id}`

const parseRunnableKey = (key: string): { readonly kind: RunnableKind; readonly id: string } | null => {
  const separator = key.indexOf(':')
  if (separator < 0) {
    return null
  }
  const kind = key.slice(0, separator)
  const id = key.slice(separator + 1)
  return kind === 'workflow' || kind === 'delegate-workflow' ? { kind, id } : null
}

/** Delegate workflows are optional: the library still works when that service is not running. */
const listRunnable = async (): Promise<readonly Runnable[]> => {
  const [workflows, delegates] = await Promise.all([
    workflowApi.list(),
    delegateWorkflowApi.list().catch(() => [] as readonly WorkflowSummary[]),
  ])
  return [
    ...workflows.map((item) => ({ ...item, kind: 'workflow' as const })),
    ...delegates.map((item) => ({ ...item, kind: 'delegate-workflow' as const })),
  ]
}

type WorkItemInputFormProps = {
  readonly workflowId: string
  readonly kind: RunnableKind
  readonly type: TypeNode
  readonly onCancel: () => void
  readonly onSubmitted: (workItemId: string) => void
}

/** Owns the TanStack form for one workflow's input schema; remount (via `key`) to reset it. */
const WorkItemInputForm = ({ workflowId, kind, type, onCancel, onSubmitted }: WorkItemInputFormProps) => {
  const [submitError, setSubmitError] = useState<string | null>(null)
  // Field names are runtime paths from the input schema, so the form is typed loosely here.
  const form = useForm({
    defaultValues: defaultValues(type) as { input: unknown },
    // Validate the whole form on submit, then keep errors current as fields change.
    validationLogic: revalidateLogic(),
    validators: {
      onDynamic: ({ value }) => {
        const errors = validateInput(type, value as InputFormValues)
        return Object.keys(errors).length === 0 ? undefined : ({ fields: errors } as never)
      },
    },
    onSubmit: async ({ value }) => {
      setSubmitError(null)
      try {
        const data = toPayload(type, value as InputFormValues)
        const result = await submitWorkflowWorkItem({ workflowId, kind, data })
        onSubmitted(result.workItemId)
      } catch (err) {
        setSubmitError(err instanceof Error ? err.message : 'Could not submit work item')
      }
    },
  })

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
        event.stopPropagation()
        void form.handleSubmit()
      }}
      className="flex flex-col gap-6"
    >
      <form.Subscribe selector={(state) => state.isSubmitting}>
        {(submitting) => (
          <>
            <div className="flex flex-col gap-2">
              <span className="text-xs tracking-[0.16em] text-muted uppercase">Input</span>
              <SchemaField
                form={form as unknown as SchemaForm}
                name="input"
                label="Input"
                type={type}
                disabled={submitting}
                root
              />
            </div>
            {submitError ? <p className="text-sm text-signal">{submitError}</p> : null}
            <FormActions canSubmit submitting={submitting} onCancel={onCancel} />
          </>
        )}
      </form.Subscribe>
    </form>
  )
}

export const CreateWorkflowWorkItemForm = ({
  onCancel,
  onSubmitted,
}: CreateWorkflowWorkItemFormProps) => {
  const [workflows, setWorkflows] = useState<readonly Runnable[] | null>(null)
  const [selectedKey, setSelectedKey] = useState('')
  const selected = parseRunnableKey(selectedKey)
  const [inputType, setInputType] = useState<TypeNode | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [loadingLibrary, setLoadingLibrary] = useState(true)

  useEffect(() => {
    let cancelled = false
    void listRunnable()
      .then((items) => {
        if (cancelled) {
          return
        }
        // Only a published version can be run.
        const runnable = items.filter((item) => item.publishedVersion !== null)
        setWorkflows(runnable)
        const first = runnable[0]
        setSelectedKey((current) => current || (first ? runnableKey(first.kind, first.id) : ''))
        setLoadingLibrary(false)
      })
      .catch((err: unknown) => {
        if (cancelled) {
          return
        }
        setError(err instanceof Error ? err.message : 'Could not load workflows')
        setWorkflows([])
        setLoadingLibrary(false)
      })
    return () => {
      cancelled = true
    }
  }, [])

  useEffect(() => {
    setInputType(null)
    if (selected === null) {
      return
    }
    let cancelled = false
    setError(null)
    const api = selected.kind === 'workflow' ? workflowApi : delegateWorkflowApi
    void api
      .get(selected.id)
      .then((detail) => {
        if (!cancelled) {
          setInputType(readInputType(detail))
        }
      })
      .catch((err: unknown) => {
        if (!cancelled) {
          setError(err instanceof Error ? err.message : 'Could not load workflow input')
        }
      })
    return () => {
      cancelled = true
    }
  }, [selectedKey])

  return (
    <div className="flex flex-col gap-6 border border-line bg-surface px-5 py-6">
      <div className="flex flex-col gap-1">
        <p className="text-xs tracking-[0.16em] text-muted uppercase">Workflow work item</p>
        <p className="text-sm text-muted">
          Attach a new work item to a workflow and put it on the pending queue.
        </p>
      </div>

      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Workflow</span>
        <select
          value={selectedKey}
          disabled={loadingLibrary || (workflows?.length ?? 0) === 0}
          onChange={(event) => setSelectedKey(event.target.value)}
          className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        >
          {loadingLibrary ? <option value="">Loading…</option> : null}
          {!loadingLibrary && (workflows?.length ?? 0) === 0 ? (
            <option value="">No workflows saved</option>
          ) : null}
          {workflows?.map((workflow) => (
            <option key={runnableKey(workflow.kind, workflow.id)} value={runnableKey(workflow.kind, workflow.id)}>
              {workflow.kind === 'delegate-workflow' ? 'Delegate · ' : ''}
              {workflow.name} ({workflow.id.slice(0, 8)})
            </option>
          ))}
        </select>
      </label>

      {inputType !== null && selected !== null ? (
        <WorkItemInputForm
          key={selectedKey}
          workflowId={selected.id}
          kind={selected.kind}
          type={inputType}
          onCancel={onCancel}
          onSubmitted={onSubmitted}
        />
      ) : (
        <>
          {error ? (
            <p className="text-sm text-signal">{error}</p>
          ) : selected !== null ? (
            <p className="text-sm text-muted">Loading input…</p>
          ) : null}
          <FormActions canSubmit={false} submitting={false} onCancel={onCancel} />
        </>
      )}
    </div>
  )
}
