import { useEffect, useMemo, useState } from 'react'
import { revalidateLogic, useForm } from '@tanstack/react-form'
import type { TypeNode } from '@orchestraion/type-schema'
import { delegateWorkflowApi } from '../../delegateWorkflows/api'
import { omitPayloadField, splitActions } from '../../webhooks/api'
import type { WebhookRuleDraft, WebhookTargetKind } from '../../webhooks/types'
import { workflowApi } from '../../workflows/api'
import type { WorkflowSummary } from '../../workflows/types'
import {
  defaultValues,
  readInputType,
  toPayload,
  validateInput,
  type InputFormValues,
} from '../../workItems/inputForm'
import { SchemaField, type SchemaForm } from '../molecules/SchemaField'

type WebhookRuleFormProps = {
  readonly initial?: WebhookRuleDraft
  readonly submitLabel: string
  readonly onCancel: () => void
  readonly onSubmit: (draft: WebhookRuleDraft) => Promise<void>
}

type Runnable = WorkflowSummary & { readonly kind: WebhookTargetKind }

const runnableKey = (kind: WebhookTargetKind, id: string): string => `${kind}:${id}`

const parseRunnableKey = (key: string): { readonly kind: WebhookTargetKind; readonly id: string } | null => {
  const separator = key.indexOf(':')
  if (separator < 0) {
    return null
  }
  const kind = key.slice(0, separator)
  const id = key.slice(separator + 1)
  return kind === 'workflow' || kind === 'delegate-workflow' ? { kind, id } : null
}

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

const withoutPayloadField = (type: TypeNode, payloadField: string): TypeNode => {
  const field = payloadField.trim()
  if (type.kind !== 'object' || field === '') {
    return type
  }
  return {
    ...type,
    properties: type.properties.filter((property) => property.name !== field),
  }
}

const asRecord = (value: unknown): Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : {}

const staticDefaults = (type: TypeNode, initialData: Record<string, unknown>): { input: unknown } => ({
  input: {
    ...(typeof defaultValues(type).input === 'object' &&
    defaultValues(type).input !== null &&
    !Array.isArray(defaultValues(type).input)
      ? (defaultValues(type).input as object)
      : {}),
    ...initialData,
  },
})

export const WebhookRuleForm = ({
  initial,
  submitLabel,
  onCancel,
  onSubmit,
}: WebhookRuleFormProps) => {
  const [event, setEvent] = useState(initial?.event ?? '')
  const [owner, setOwner] = useState(initial?.owner ?? '')
  const [repo, setRepo] = useState(initial?.repo ?? '')
  const [payloadField, setPayloadField] = useState(initial?.payloadField ?? 'payload')
  const [actions, setActions] = useState((initial?.actions ?? []).join(', '))
  const [workflows, setWorkflows] = useState<readonly Runnable[] | null>(null)
  const [selectedKey, setSelectedKey] = useState(
    initial ? runnableKey(initial.targetKind, initial.workflowId) : '',
  )
  const selected = parseRunnableKey(selectedKey)
  const [inputType, setInputType] = useState<TypeNode | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)
  const [loadingLibrary, setLoadingLibrary] = useState(true)
  const schemaType = useMemo(
    () => (inputType === null ? null : withoutPayloadField(inputType, payloadField)),
    [inputType, payloadField],
  )
  const form = useForm({
    defaultValues: { input: {} } as { input: unknown },
    validationLogic: revalidateLogic(),
    validators: {
      onDynamic: ({ value }) => {
        if (schemaType === null) {
          return
        }
        const errors = validateInput(schemaType, value as InputFormValues)
        return Object.keys(errors).length === 0 ? undefined : ({ fields: errors } as never)
      },
    },
  })

  useEffect(() => {
    let cancelled = false
    void listRunnable()
      .then((items) => {
        if (cancelled) {
          return
        }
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

  useEffect(() => {
    if (schemaType === null) {
      return
    }
    form.reset(staticDefaults(schemaType, omitPayloadField(initial?.data ?? {}, payloadField)))
  }, [schemaType, payloadField, initial, form])

  const handleSubmit = async (submitEvent: { preventDefault: () => void }) => {
    submitEvent.preventDefault()
    setError(null)
    if (event.trim() === '') {
      setError('Event is required.')
      return
    }
    if (payloadField.trim() === '') {
      setError('Payload field is required.')
      return
    }
    if (selected === null) {
      setError('Choose a workflow.')
      return
    }
    const data =
      schemaType === null
        ? omitPayloadField(initial?.data ?? {}, payloadField)
        : omitPayloadField(asRecord(toPayload(schemaType, form.state.values as InputFormValues)), payloadField)
    setSaving(true)
    try {
      await onSubmit({
        event: event.trim(),
        owner: owner.trim(),
        repo: repo.trim(),
        targetKind: selected.kind,
        workflowId: selected.id,
        data,
        payloadField: payloadField.trim(),
        actions: splitActions(actions),
      })
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save webhook rule')
    } finally {
      setSaving(false)
    }
  }

  return (
    <form noValidate onSubmit={(submitEvent) => void handleSubmit(submitEvent)} className="flex flex-col gap-6 border border-line bg-surface px-5 py-6">
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Event</span>
        <input
          value={event}
          disabled={saving}
          onChange={(change) => setEvent(change.target.value)}
          placeholder="push"
          className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>
      <div className="grid gap-4 sm:grid-cols-2">
        <label className="flex flex-col gap-2">
          <span className="text-xs tracking-[0.16em] text-muted uppercase">Owner</span>
          <input
            value={owner}
            disabled={saving}
            onChange={(change) => setOwner(change.target.value)}
            placeholder="optional"
            className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
          />
        </label>
        <label className="flex flex-col gap-2">
          <span className="text-xs tracking-[0.16em] text-muted uppercase">Repo</span>
          <input
            value={repo}
            disabled={saving}
            onChange={(change) => setRepo(change.target.value)}
            placeholder="optional"
            className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
          />
        </label>
      </div>
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Workflow</span>
        <select
          value={selectedKey}
          disabled={saving || loadingLibrary || (workflows?.length ?? 0) === 0}
          onChange={(change) => setSelectedKey(change.target.value)}
          className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        >
          {loadingLibrary ? <option value="">Loading…</option> : null}
          {!loadingLibrary && (workflows?.length ?? 0) === 0 ? (
            <option value="">No published workflows</option>
          ) : null}
          {workflows?.map((workflow) => (
            <option key={runnableKey(workflow.kind, workflow.id)} value={runnableKey(workflow.kind, workflow.id)}>
              {workflow.kind === 'delegate-workflow' ? 'Delegate · ' : ''}
              {workflow.name} ({workflow.id.slice(0, 8)})
            </option>
          ))}
        </select>
      </label>
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Actions</span>
        <input
          value={actions}
          disabled={saving}
          onChange={(change) => setActions(change.target.value)}
          placeholder="optional, comma-separated"
          className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Payload field</span>
        <input
          value={payloadField}
          disabled={saving}
          onChange={(change) => setPayloadField(change.target.value)}
          className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>
      {schemaType !== null ? (
        <div className="flex flex-col gap-2">
          <span className="text-xs tracking-[0.16em] text-muted uppercase">Static inputs</span>
          <SchemaField
            form={form as unknown as SchemaForm}
            name="input"
            label="Input"
            type={schemaType}
            disabled={saving}
            root
          />
        </div>
      ) : selected !== null ? (
        <p className="text-sm text-muted">Loading input…</p>
      ) : null}
      {error ? <p className="text-sm text-signal">{error}</p> : null}
      <div className="flex flex-wrap gap-3">
        <button
          type="submit"
          disabled={saving || selected === null}
          className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          {saving ? 'Saving…' : submitLabel}
        </button>
        <button
          type="button"
          disabled={saving}
          onClick={onCancel}
          className="border border-line px-4 py-2 text-xs tracking-[0.16em] text-muted uppercase disabled:opacity-50"
        >
          Cancel
        </button>
      </div>
    </form>
  )
}
