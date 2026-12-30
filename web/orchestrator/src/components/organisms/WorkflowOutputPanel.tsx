import { prettyTypeScript } from '@orchestraion/type-schema'
import type { WorkflowConnection, WorkflowNode } from '../../workflows/types'

type WorkflowOutputPanelProps = {
  readonly node: WorkflowNode
  readonly disabled: boolean
  /** When given, ports with no feeder are listed as spares instead of inherited types. */
  readonly connections?: readonly WorkflowConnection[]
  readonly onChange: (node: WorkflowNode) => void
}

/** Read-only view of the static output node: its input types are inherited from what feeds them. */
export const WorkflowOutputPanel = ({
  node,
  disabled,
  connections,
  onChange,
}: WorkflowOutputPanelProps) => {
  const connected = connections
    ? new Set(connections.map((connection) => connection.inputPortId))
    : null
  const ports = connected ? node.inputs.filter((port) => connected.has(port.id)) : node.inputs

  return (
    <aside
      data-workflow-output-panel
      className="flex h-full min-h-0 flex-col gap-4 overflow-y-auto border-l border-line bg-surface px-4 py-4"
    >
      <p className="text-xs tracking-[0.16em] text-muted uppercase">Output</p>
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Name</span>
        <input
          value={node.name}
          disabled={disabled}
          onChange={(event) => onChange({ ...node, name: event.target.value })}
          className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>
      <p className="text-sm text-muted">
        The value delivered here becomes the run&apos;s output. Its type is inherited from the
        connected port and cannot be edited.
      </p>
      {ports.length === 0 ? (
        <pre className="border border-line bg-ink px-3 py-2 font-mono text-xs text-muted">unknown</pre>
      ) : (
        ports.map((port) => (
          <div key={port.id} className="flex flex-col gap-2">
            <p className="text-xs tracking-[0.16em] text-muted uppercase">{port.name}</p>
            <pre
              data-inherited-schema={port.id}
              className="border border-line bg-ink px-3 py-2 font-mono text-xs text-muted"
            >
              {safePretty(port.schema)}
            </pre>
          </div>
        ))
      )}
    </aside>
  )
}

const safePretty = (schema: string): string => {
  try {
    return prettyTypeScript(schema)
  } catch {
    return schema
  }
}
