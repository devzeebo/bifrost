import { useEffect, useState } from 'react'
import { normalizeTypeScript, prettyTypeScript } from '@orchestraion/type-schema'
import {
  buildDelegateGateSpec,
  buildExecuteWorkflowSpec,
  connectedInputUnion,
  DEFAULT_INPUT_TRANSFORMER,
  DEFAULT_OUTPUT_TRANSFORMER,
  MAX_DELEGATE_GATE_POLL_INTERVAL_SECONDS,
  readDelegateGateSpec,
  readExecuteWorkflowSpec,
  workItemSchema,
  type DelegateGateSpecFields,
  type ExecuteWorkflowSpecFields,
} from '../../delegateWorkflows/drawing'
import { useSubWorkflowShape } from '../../delegateWorkflows/useSubWorkflowShape'
import {
  EXECUTE_WORKFLOW_STYLE,
  GATE_STYLE,
  isExecuteWorkflowNode,
  isGateNode,
  isWorkflowOutputNode,
  isWorkItemInputNode,
  WORK_ITEM_INPUT_STYLE,
} from '../../workflows/drawing'
import type { WorkflowNode } from '../../workflows/types'
import { useWorkflowLibrary } from '../../workflows/useWorkflowLibrary'
import type { EditorNodePanelProps } from './WorkflowEditor'
import { WorkflowOutputPanel } from './WorkflowOutputPanel'

export const DelegateWorkflowNodePanel = (props: EditorNodePanelProps) => {
  const { node } = props
  if (!node) {
    return (
      <aside className={panelClass}>
        <p className={labelClass}>Node</p>
        <p className="text-sm text-muted">
          Select a node to pick its workflow and edit its transformers.
        </p>
      </aside>
    )
  }
  if (isWorkflowOutputNode(node)) {
    return (
      <WorkflowOutputPanel
        node={node}
        disabled={props.disabled}
        connections={props.drawing.connections}
        onChange={props.onChange}
      />
    )
  }
  if (isWorkItemInputNode(node)) {
    return <WorkItemInputPanel key={node.id} {...props} node={node} />
  }
  if (isExecuteWorkflowNode(node)) {
    return <ExecuteWorkflowPanel key={node.id} {...props} node={node} />
  }
  if (isGateNode(node)) {
    return <GatePanel key={node.id} {...props} node={node} />
  }
  return (
    <aside className={panelClass}>
      <p className="text-sm text-signal">
        Delegate workflows only allow work item, execute workflow, gate, and output nodes.
      </p>
    </aside>
  )
}

type NodePanelProps = EditorNodePanelProps & { readonly node: WorkflowNode }

const WorkItemInputPanel = ({ node, disabled, onChange, onDraftDirty }: NodePanelProps) => {
  const committed = readInputSchema(node)
  const [text, setText] = useState(() => pretty(committed))
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    onDraftDirty(text !== pretty(committed))
  }, [committed, onDraftDirty, text])
  useEffect(() => () => onDraftDirty(false), [onDraftDirty])

  const apply = () => {
    try {
      const inputSchema = normalizeTypeScript(text)
      setError(null)
      setText(prettyTypeScript(inputSchema))
      onChange({
        ...node,
        definition: { style: WORK_ITEM_INPUT_STYLE, spec: { inputSchema } },
        outputs: node.outputs.map((port, index) =>
          index === 0 ? { ...port, schema: workItemSchema(inputSchema) } : port,
        ),
      })
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : 'Input type must be a valid TypeScript type.')
    }
  }

  return (
    <aside className={panelClass}>
      <p className={labelClass}>Work item input</p>
      <NameField node={node} disabled={disabled} onChange={onChange} />
      <label className="flex flex-col gap-2">
        <span className={labelClass}>Input type</span>
        <textarea
          value={text}
          disabled={disabled}
          onChange={(event) => setText(event.target.value)}
          onBlur={apply}
          rows={8}
          spellCheck={false}
          className={codeClass}
        />
        {error ? <p className="text-sm text-signal">{error}</p> : null}
      </label>
      <TypeBlock label="Output type" schema={node.outputs[0]?.schema ?? 'unknown'} />
    </aside>
  )
}

const ExecuteWorkflowPanel = ({
  node,
  drawing,
  disabled,
  onChange,
  onDelete,
  onRemovePort,
  onDraftDirty,
}: NodePanelProps) => {
  const fields = readExecuteWorkflowSpec(node.definition?.spec)
  const library = useWorkflowLibrary()
  const shape = useSubWorkflowShape(fields.workflowId)
  const outPort = node.outputs[0]
  const [outText, setOutText] = useState(() => pretty(outPort?.schema ?? 'unknown'))
  const [outError, setOutError] = useState<string | null>(null)
  const connected = new Set(drawing.connections.map((connection) => connection.inputPortId))
  const connectedInputs = node.inputs.filter((port) => connected.has(port.id))
  const subOutput = shape.status === 'ready' ? shape.shape.outputSchema : null
  const hasOutputTransformer = fields.outputTransformer.trim() !== ''

  const commit = (patch: Partial<ExecuteWorkflowSpecFields>, outSchema?: string) => {
    const next = { ...fields, ...patch }
    onChange({
      ...node,
      outputs:
        outSchema === undefined
          ? node.outputs
          : node.outputs.map((port, index) => (index === 0 ? { ...port, schema: outSchema } : port)),
      definition: { style: EXECUTE_WORKFLOW_STYLE, spec: buildExecuteWorkflowSpec(next) },
    })
  }

  // Without an output transformer the node emits the sub-workflow output unchanged.
  useEffect(() => {
    if (subOutput !== null && !hasOutputTransformer && outPort && outPort.schema !== subOutput) {
      commit({}, subOutput)
      setOutText(pretty(subOutput))
    }
  })

  useEffect(() => {
    onDraftDirty(hasOutputTransformer && outText !== pretty(outPort?.schema ?? 'unknown'))
  }, [hasOutputTransformer, onDraftDirty, outPort?.schema, outText])
  useEffect(() => () => onDraftDirty(false), [onDraftDirty])

  const applyOutSchema = () => {
    try {
      const schema = normalizeTypeScript(outText)
      setOutError(null)
      setOutText(prettyTypeScript(schema))
      commit({}, schema)
    } catch (caught) {
      setOutError(caught instanceof Error ? caught.message : 'Output type must be a valid TypeScript type.')
    }
  }

  return (
    <aside className={panelClass} data-execute-workflow-panel>
      <div className="flex items-center justify-between gap-3">
        <p className={labelClass}>Execute workflow</p>
        <button
          type="button"
          disabled={disabled}
          onClick={() => onDelete(node.id)}
          className="text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          Delete
        </button>
      </div>
      <NameField node={node} disabled={disabled} onChange={onChange} />

      <label className="flex flex-col gap-2">
        <span className={labelClass}>Workflow</span>
        <select
          aria-label="Workflow"
          value={fields.workflowId ?? ''}
          disabled={disabled || library.status !== 'ready'}
          onChange={(event) => {
            const workflowId = event.target.value === '' ? null : event.target.value
            const picked =
              library.status === 'ready' ? library.items.find((item) => item.id === workflowId) : undefined
            onChange({
              ...node,
              name: picked && node.name === 'Execute workflow' ? picked.name : node.name,
              definition: {
                style: EXECUTE_WORKFLOW_STYLE,
                spec: buildExecuteWorkflowSpec({ ...fields, workflowId }),
              },
            })
          }}
          className={inputClass}
        >
          <option value="">
            {library.status === 'loading' ? 'Loading…' : 'Choose a workflow'}
          </option>
          {library.status === 'ready'
            ? library.items.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.name}
                  {item.publishedVersion === null ? ' (unpublished)' : ''}
                </option>
              ))
            : null}
        </select>
        {library.status === 'error' ? <p className="text-sm text-signal">{library.message}</p> : null}
      </label>

      {shape.status === 'loading' ? <p className="text-sm text-muted">Loading workflow types…</p> : null}
      {shape.status === 'error' ? <p className="text-sm text-signal">{shape.message}</p> : null}
      {shape.status === 'ready' ? (
        <>
          <TypeBlock label="Workflow input" schema={shape.shape.inputSchema} />
          <TypeBlock label="Workflow output" schema={shape.shape.outputSchema} />
        </>
      ) : null}

      <label className="flex flex-col gap-2">
        <span className={labelClass}>Routing hint</span>
        <textarea
          value={fields.description}
          disabled={disabled}
          placeholder="When should this workflow run next? Shown to the router when several branches are possible."
          onChange={(event) => commit({ description: event.target.value })}
          rows={3}
          className="border border-line bg-ink px-3 py-2 text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>

      <div className="flex flex-col gap-3">
        <p className={labelClass}>Input transformers</p>
        {connectedInputs.length === 0 ? (
          <p className="text-sm text-muted">Connect an input to add its transformer.</p>
        ) : null}
        {connectedInputs.map((port) => {
          const body = fields.inputTransformers[port.id] ?? ''
          return (
            <div key={port.id} data-input-transformer={port.id} className="flex flex-col gap-2 border border-line px-3 py-3">
              <div className="flex items-center justify-between gap-2">
                <span className="text-sm text-fg">{port.name}</span>
                <button
                  type="button"
                  disabled={disabled}
                  onClick={() => onRemovePort(port.id)}
                  className="text-[0.65rem] tracking-[0.12em] text-signal uppercase disabled:opacity-50"
                >
                  Remove port
                </button>
              </div>
              <TypeBlock label="Receives" schema={port.schema} />
              {shape.status === 'ready' ? (
                <TypeBlock label="Must produce" schema={workItemSchema(shape.shape.inputSchema)} />
              ) : null}
              <textarea
                aria-label={`Input transformer for ${port.name}`}
                value={body}
                disabled={disabled}
                placeholder="Empty: the received value must already be the work item and is forwarded unchanged."
                onChange={(event) =>
                  commit({ inputTransformers: { ...fields.inputTransformers, [port.id]: event.target.value } })
                }
                rows={body === '' ? 2 : 8}
                spellCheck={false}
                className={codeClass}
              />
              {body === '' ? (
                <button
                  type="button"
                  disabled={disabled}
                  onClick={() =>
                    commit({
                      inputTransformers: { ...fields.inputTransformers, [port.id]: DEFAULT_INPUT_TRANSFORMER },
                    })
                  }
                  className="self-start border border-line px-3 py-1 text-[0.65rem] tracking-[0.12em] text-fg uppercase disabled:opacity-50"
                >
                  Add transformer
                </button>
              ) : null}
            </div>
          )
        })}
      </div>

      <div className="flex flex-col gap-2" data-output-transformer>
        <p className={labelClass}>Output transformer</p>
        <TypeBlock label="input" schema={connectedInputUnion(node, drawing.connections)} />
        <TypeBlock label="output" schema={subOutput ?? 'unknown'} />
        <textarea
          aria-label="Output transformer"
          value={fields.outputTransformer}
          disabled={disabled}
          placeholder="Empty: the node emits the workflow output unchanged."
          onChange={(event) => {
            const outputTransformer = event.target.value
            const clearing = outputTransformer.trim() === ''
            commit({ outputTransformer }, clearing && subOutput !== null ? subOutput : undefined)
            if (clearing && subOutput !== null) {
              setOutText(pretty(subOutput))
            }
          }}
          rows={hasOutputTransformer ? 8 : 2}
          spellCheck={false}
          className={codeClass}
        />
        {hasOutputTransformer ? null : (
          <button
            type="button"
            disabled={disabled}
            onClick={() => commit({ outputTransformer: DEFAULT_OUTPUT_TRANSFORMER })}
            className="self-start border border-line px-3 py-1 text-[0.65rem] tracking-[0.12em] text-fg uppercase disabled:opacity-50"
          >
            Add transformer
          </button>
        )}
      </div>

      {hasOutputTransformer ? (
        <label className="flex flex-col gap-2">
          <span className={labelClass}>{outPort?.name ?? 'out'} type</span>
          <textarea
            aria-label="Output port type"
            value={outText}
            disabled={disabled}
            onChange={(event) => setOutText(event.target.value)}
            onBlur={applyOutSchema}
            rows={4}
            spellCheck={false}
            className={codeClass}
          />
          {outError ? <p className="text-sm text-signal">{outError}</p> : null}
        </label>
      ) : (
        <TypeBlock label={`${outPort?.name ?? 'out'} type (inherited)`} schema={outPort?.schema ?? 'unknown'} />
      )}
    </aside>
  )
}

const GatePanel = ({ node, drawing, disabled, onChange, onDelete }: NodePanelProps) => {
  const fields = readDelegateGateSpec(node.definition?.spec)
  const outPort = node.outputs[0]

  const commit = (patch: Partial<DelegateGateSpecFields>) =>
    onChange({
      ...node,
      definition: { style: GATE_STYLE, spec: buildDelegateGateSpec({ ...fields, ...patch }) },
    })

  return (
    <aside className={panelClass} data-gate-panel>
      <div className="flex items-center justify-between gap-3">
        <p className={labelClass}>Gate</p>
        <button
          type="button"
          disabled={disabled}
          onClick={() => onDelete(node.id)}
          className="text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          Delete
        </button>
      </div>
      <NameField node={node} disabled={disabled} onChange={onChange} />
      <p className="text-sm text-muted">
        Waits until the script reports ready, then forwards the value it sets on{' '}
        <code className="font-mono text-xs">outputs.{outPort?.name ?? 'out'}</code>, or the incoming
        value unchanged.
      </p>
      <p className="text-sm text-muted">
        Return <code className="font-mono text-xs">navigate: 'Fix'</code> to go straight to a
        connected node (by name or id), or{' '}
        <code className="font-mono text-xs">navigate: 'decide'</code> with{' '}
        <code className="font-mono text-xs">allowed: [...]</code> to let the router pick among those.
        Without <code className="font-mono text-xs">navigate</code>, the router picks from every
        connection.
      </p>

      <label className="flex flex-col gap-2">
        <span className={labelClass}>Routing hint</span>
        <textarea
          value={fields.description}
          disabled={disabled}
          placeholder="When should this gate be next? Shown to the router when several branches are possible."
          onChange={(event) => commit({ description: event.target.value })}
          rows={3}
          className="border border-line bg-ink px-3 py-2 text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>

      <label className="flex flex-col gap-2">
        <span className={labelClass}>Re-check every (seconds)</span>
        <input
          type="number"
          min={1}
          max={MAX_DELEGATE_GATE_POLL_INTERVAL_SECONDS}
          step={1}
          value={fields.pollIntervalSeconds ?? ''}
          disabled={disabled}
          placeholder="1"
          onChange={(event) =>
            commit({
              pollIntervalSeconds: event.target.value === '' ? null : Number(event.target.value),
            })
          }
          className="border border-line bg-ink px-3 py-2 text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
        {pollIntervalProblem(fields.pollIntervalSeconds) ? (
          <p className="text-sm text-signal">{pollIntervalProblem(fields.pollIntervalSeconds)}</p>
        ) : null}
      </label>

      <label className="flex flex-col gap-2">
        <span className={labelClass}>Gate script</span>
        <textarea
          aria-label="Gate script"
          value={fields.body}
          disabled={disabled}
          onChange={(event) => commit({ body: event.target.value })}
          rows={10}
          spellCheck={false}
          className={codeClass}
        />
        {fields.body.trim() === '' ? (
          <p className="text-sm text-signal">A gate needs a script.</p>
        ) : null}
      </label>

      <TypeBlock label="inputs" schema={connectedInputUnion(node, drawing.connections)} />
      <TypeBlock label={`${outPort?.name ?? 'out'} type (inherited)`} schema={outPort?.schema ?? 'unknown'} />
    </aside>
  )
}

const pollIntervalProblem = (seconds: number | null): string | null =>
  seconds === null ||
  (Number.isInteger(seconds) && seconds >= 1 && seconds <= MAX_DELEGATE_GATE_POLL_INTERVAL_SECONDS)
    ? null
    : `Use a whole number of seconds from 1 to ${MAX_DELEGATE_GATE_POLL_INTERVAL_SECONDS}.`

const NameField = ({
  node,
  disabled,
  onChange,
}: {
  readonly node: WorkflowNode
  readonly disabled: boolean
  readonly onChange: (node: WorkflowNode) => void
}) => (
  <label className="flex flex-col gap-2">
    <span className={labelClass}>Name</span>
    <input
      value={node.name}
      disabled={disabled}
      onChange={(event) => onChange({ ...node, name: event.target.value })}
      className={inputClass}
    />
  </label>
)

const TypeBlock = ({ label, schema }: { readonly label: string; readonly schema: string }) => (
  <div className="flex flex-col gap-1">
    <p className="text-[0.65rem] tracking-[0.12em] text-muted uppercase">{label}</p>
    <pre className="overflow-x-auto border border-line bg-ink px-3 py-2 font-mono text-xs text-muted">
      {pretty(schema)}
    </pre>
  </div>
)

const readInputSchema = (node: WorkflowNode): string => {
  const spec = node.definition?.spec
  return spec !== null &&
    typeof spec === 'object' &&
    'inputSchema' in spec &&
    typeof spec.inputSchema === 'string'
    ? spec.inputSchema
    : 'unknown'
}

const pretty = (schema: string): string => {
  try {
    return prettyTypeScript(schema)
  } catch {
    return schema
  }
}

const panelClass =
  'flex h-full min-h-0 flex-col gap-4 overflow-y-auto border-l border-line bg-surface px-4 py-4'
const labelClass = 'text-xs tracking-[0.16em] text-muted uppercase'
const inputClass =
  'border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50'
const codeClass =
  'border border-line bg-ink px-3 py-2 font-mono text-xs text-fg outline-none focus:border-signal-dim disabled:opacity-50'
