import { useEffect, useState } from 'react'
import {
  createCapability,
  getCapability,
  listSkillVersions,
  publishSkill,
  saveDerivedSkill,
} from '../../capabilities/api'
import type {
  CapabilityDetail,
  CapabilitySummary,
  SkillVersionSummary,
} from '../../capabilities/types'
import { useCapabilityLibrary } from '../../capabilities/useCapabilityLibrary'
import {
  ORCHESTRAION_NODE_IMAGE,
  buildGateSpec,
  buildHarnessSpec,
  buildRetrySpec,
  buildScriptSpec,
  definitionForStyle,
  GATE_STYLE,
  isRetryNode,
  isWorkflowOutputNode,
  isWorkItemInputNode,
  blankPort,
  nextUniquePortName,
  readGateSpec,
  readHarnessSpec,
  readRetrySpec,
  readScriptSpec,
  RETRY_INPUT_PORT,
  RETRY_OUTPUT_PORT,
  RETRY_RETRY_PORT,
  RETRY_STYLE,
  SCRIPT_IMAGES,
  WORK_ITEM_OUTPUT_SCHEMA,
  type SkillRef,
} from '../../workflows/drawing'
import {
  coerceToTypeScript,
  normalizeTypeScript,
  prettyTypeScript,
} from '@orchestraion/type-schema'
import type { WorkflowNode, WorkflowPort } from '../../workflows/types'
import { WorkflowOutputPanel } from './WorkflowOutputPanel'

type WorkflowNodePanelProps = {
  readonly node: WorkflowNode | null
  readonly disabled?: boolean
  readonly onDraftDirty: (dirty: boolean) => void
  readonly onChange: (node: WorkflowNode) => void
  readonly onRemovePort: (portId: string) => void
  readonly onDelete: (nodeId: string) => void
}

export const WorkflowNodePanel = ({
  node,
  disabled = false,
  onDraftDirty,
  onChange,
  onRemovePort,
  onDelete,
}: WorkflowNodePanelProps) => {
  const [inputSchemaText, setInputSchemaText] = useState('unknown')
  const [inputSchemaError, setInputSchemaError] = useState<string | null>(null)
  const [schemaDrafts, setSchemaDrafts] = useState<Readonly<Record<string, string>>>({})
  const [skillDrafts, setSkillDrafts] = useState<readonly SkillRef[]>([])

  const workItemInput = node !== null && isWorkItemInputNode(node)
  const definitionStyle = node?.definition?.style ?? 'script'
  const scriptFields = readScriptSpec(node?.definition?.spec)
  const harnessFields = readHarnessSpec(node?.definition?.spec)
  const gateFields = readGateSpec(node?.definition?.spec)
  const retryFields = readRetrySpec(node?.definition?.spec)

  useEffect(() => {
    setInputSchemaText(schemaText(readInputSchema(node)))
    setInputSchemaError(null)
    setSchemaDrafts({})
    if (node && !isWorkItemInputNode(node)) {
      setSkillDrafts(readSkillsFromDefinition(node.definition ?? { style: 'script', spec: null }))
    } else {
      setSkillDrafts([])
    }
  }, [node?.id])

  useEffect(() => {
    if (!node) {
      onDraftDirty(false)
      return
    }
    if (workItemInput) {
      onDraftDirty(inputSchemaText !== schemaText(readInputSchema(node)))
      return
    }
    const hasIncompleteSkill = skillDrafts.some((skill) => skill.capabilityId === '')
    const schemaDirty = Object.entries(schemaDrafts).some(([portId, text]) => {
      const port = [...node.inputs, ...node.outputs].find((candidate) => candidate.id === portId)
      return port !== undefined && text !== schemaText(port.schema)
    })
    onDraftDirty(hasIncompleteSkill || schemaDirty)
  }, [node, onDraftDirty, schemaDrafts, inputSchemaText, workItemInput, skillDrafts])

  if (!node) {
    return (
      <aside className="flex h-full min-h-0 flex-col gap-3 overflow-y-auto border-l border-line bg-surface px-4 py-4">
        <p className="text-xs tracking-[0.16em] text-muted uppercase">Node</p>
        <p className="text-sm text-muted">Select a node to edit its definition and ports.</p>
      </aside>
    )
  }

  if (isWorkflowOutputNode(node)) {
    return <WorkflowOutputPanel node={node} disabled={disabled} onChange={onChange} />
  }

  const updatePort = (
    kind: 'inputs' | 'outputs',
    portId: string,
    patch: Partial<WorkflowPort>,
  ) => {
    onChange({
      ...node,
      [kind]: node[kind].map((port) => (port.id === portId ? { ...port, ...patch } : port)),
    })
  }

  const addPort = (kind: 'inputs' | 'outputs') => {
    const base = kind === 'inputs' ? 'in' : 'out'
    const label = nextUniquePortName(base, node[kind])
    onChange({
      ...node,
      [kind]: [...node[kind], blankPort(crypto.randomUUID(), label)],
    })
  }

  const applyInputSchema = () => {
    try {
      const inputSchema = normalizeTypeScript(inputSchemaText)
      setInputSchemaError(null)
      setInputSchemaText(prettyTypeScript(inputSchema))
      onChange({
        ...node,
        definition: {
          style: 'work-item-input',
          spec: { inputSchema },
        },
        outputs: node.outputs.map((port, index) =>
          index === 0 ? { ...port, schema: WORK_ITEM_OUTPUT_SCHEMA } : port,
        ),
      })
    } catch (caught) {
      setInputSchemaError(
        caught instanceof Error ? caught.message : 'Input schema must be a valid TypeScript type.',
      )
    }
  }

  const commitSkills = (skills: readonly SkillRef[]) => {
    setSkillDrafts(skills)
    const current = readHarnessSpec(node.definition?.spec)
    onChange({
      ...node,
      definition: {
        style: 'harness',
        spec: buildHarnessSpec({ primarySkill: current.primarySkill, skills }),
      },
    })
  }

  const commitPrimarySkill = (primarySkill: SkillRef | null) => {
    onChange({
      ...node,
      definition: {
        style: 'harness',
        spec: buildHarnessSpec({ primarySkill, skills: skillDrafts }),
      },
    })
  }

  return (
    <aside className="flex h-full min-h-0 flex-col gap-4 overflow-y-auto border-l border-line bg-surface px-4 py-4">
      <div className="flex items-center justify-between gap-3">
        <p className="text-xs tracking-[0.16em] text-muted uppercase">
          {workItemInput ? 'Work item input' : 'Node'}
        </p>
        {workItemInput ? null : (
          <button
            type="button"
            disabled={disabled}
            onClick={() => onDelete(node.id)}
            className="text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
          >
            Delete
          </button>
        )}
      </div>

      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Name</span>
        <input
          value={node.name}
          disabled={disabled}
          onChange={(event) => onChange({ ...node, name: event.target.value })}
          className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>

      {workItemInput ? (
        <>
          <label className="flex flex-col gap-2">
            <span className="text-xs tracking-[0.16em] text-muted uppercase">Input type</span>
            <textarea
              value={inputSchemaText}
              disabled={disabled}
              onChange={(event) => setInputSchemaText(event.target.value)}
              onBlur={applyInputSchema}
              rows={8}
              spellCheck={false}
              className="border border-line bg-ink px-3 py-2 font-mono text-xs text-fg outline-none focus:border-signal-dim disabled:opacity-50"
            />
            {inputSchemaError ? <p className="text-sm text-signal">{inputSchemaError}</p> : null}
          </label>
          <div className="flex flex-col gap-2">
            <p className="text-xs tracking-[0.16em] text-muted uppercase">Output type</p>
            <pre className="border border-line bg-ink px-3 py-2 font-mono text-xs text-muted">
              {WORK_ITEM_OUTPUT_SCHEMA}
            </pre>
          </div>
        </>
      ) : (
        <>
          <label className="flex flex-col gap-2">
            <span className="text-xs tracking-[0.16em] text-muted uppercase">Definition style</span>
            <select
              value={definitionStyle}
              disabled={disabled}
              onChange={(event) => {
                const style = event.target.value
                const next = definitionForStyle(style)
                setSkillDrafts(readSkillsFromDefinition(next))
                if (style === RETRY_STYLE) {
                  onChange({
                    ...node,
                    inputs: [
                      blankPort(crypto.randomUUID(), RETRY_RETRY_PORT),
                      blankPort(crypto.randomUUID(), RETRY_INPUT_PORT),
                    ],
                    outputs: [blankPort(crypto.randomUUID(), RETRY_OUTPUT_PORT)],
                    definition: next,
                  })
                  return
                }
                if (style === GATE_STYLE) {
                  onChange({
                    ...node,
                    inputs:
                      node.inputs.length > 0
                        ? node.inputs
                        : [blankPort(crypto.randomUUID(), 'in')],
                    outputs:
                      node.outputs.length > 0
                        ? node.outputs
                        : [
                            blankPort(crypto.randomUUID(), 'approved'),
                            blankPort(crypto.randomUUID(), 'rework'),
                          ],
                    definition: next,
                  })
                  return
                }
                onChange({ ...node, definition: next })
              }}
              className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
            >
              <option value="script">script</option>
              <option value="harness">harness</option>
              <option value={GATE_STYLE}>gate</option>
              <option value={RETRY_STYLE}>retry</option>
            </select>
          </label>

          {definitionStyle === 'harness' ? (
            <HarnessPrimarySkillEditor
              key={node.id}
              primarySkill={harnessFields.primarySkill}
              nodeName={node.name}
              disabled={disabled}
              onChange={commitPrimarySkill}
            />
          ) : null}

          {definitionStyle === 'script' ? (
            <>
              <label className="flex flex-col gap-2">
                <span className="text-xs tracking-[0.16em] text-muted uppercase">Image</span>
                <select
                  value={
                    SCRIPT_IMAGES.includes(
                      scriptFields.image as (typeof SCRIPT_IMAGES)[number],
                    )
                      ? scriptFields.image
                      : ORCHESTRAION_NODE_IMAGE
                  }
                  disabled={disabled}
                  onChange={(event) =>
                    onChange({
                      ...node,
                      definition: {
                        style: 'script',
                        spec: buildScriptSpec({
                          image: event.target.value,
                          body: scriptFields.body,
                        }),
                      },
                    })
                  }
                  className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
                >
                  {SCRIPT_IMAGES.map((image) => (
                    <option key={image} value={image}>
                      {image}
                    </option>
                  ))}
                </select>
              </label>

              <label className="flex flex-col gap-2">
                <span className="text-xs tracking-[0.16em] text-muted uppercase">Body</span>
                <textarea
                  value={scriptFields.body}
                  disabled={disabled}
                  onChange={(event) =>
                    onChange({
                      ...node,
                      definition: {
                        style: 'script',
                        spec: buildScriptSpec({
                          image: scriptFields.image,
                          body: event.target.value,
                        }),
                      },
                    })
                  }
                  rows={10}
                  className="border border-line bg-ink px-3 py-2 text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50"
                />
              </label>
            </>
          ) : null}

          {definitionStyle === GATE_STYLE ? (
            <label className="flex flex-col gap-2">
              <span className="text-xs tracking-[0.16em] text-muted uppercase">Gate body</span>
              <textarea
                value={gateFields.body}
                disabled={disabled}
                onChange={(event) =>
                  onChange({
                    ...node,
                    definition: {
                      style: GATE_STYLE,
                      spec: buildGateSpec({ body: event.target.value }),
                    },
                  })
                }
                rows={10}
                className="border border-line bg-ink px-3 py-2 font-mono text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50"
              />
              <p className="text-xs text-muted">
                Inline node. Return {'{ ready: false }'} to wait (polled at 1/s), or{' '}
                {'{ ready: true, outputs }'} to continue. Only set output ports are concluded.
              </p>
            </label>
          ) : null}

          {definitionStyle === RETRY_STYLE ? (
            <label className="flex flex-col gap-2">
              <span className="text-xs tracking-[0.16em] text-muted uppercase">Max retries</span>
              <input
                type="number"
                min={1}
                value={retryFields.maxRetries}
                disabled={disabled}
                onChange={(event) =>
                  onChange({
                    ...node,
                    definition: {
                      style: RETRY_STYLE,
                      spec: buildRetrySpec({
                        maxRetries: Number.parseInt(event.target.value, 10) || 1,
                      }),
                    },
                  })
                }
                className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
              />
              <p className="text-xs text-muted">
                Inline coalesce of retry ?? input. Ports are fixed to retry / input / out.
              </p>
            </label>
          ) : null}

          {definitionStyle === 'harness' ? (
            <WorkflowNodeSkillsEditor
              skills={skillDrafts}
              disabled={disabled}
              onChange={commitSkills}
            />
          ) : null}

          <PortList
            title="Inputs"
            ports={node.inputs}
            disabled={disabled || isRetryNode(node)}
            schemaDrafts={schemaDrafts}
            onAdd={isRetryNode(node) ? undefined : () => addPort('inputs')}
            onChange={(portId, patch) => updatePort('inputs', portId, patch)}
            onSchemaDraftChange={(portId, text) =>
              setSchemaDrafts((current) => ({ ...current, [portId]: text }))
            }
            onRemove={isRetryNode(node) ? undefined : onRemovePort}
          />
          <PortList
            title="Outputs"
            ports={node.outputs}
            disabled={disabled || isRetryNode(node)}
            schemaDrafts={schemaDrafts}
            onAdd={isRetryNode(node) ? undefined : () => addPort('outputs')}
            onChange={(portId, patch) => updatePort('outputs', portId, patch)}
            onSchemaDraftChange={(portId, text) =>
              setSchemaDrafts((current) => ({ ...current, [portId]: text }))
            }
            onRemove={isRetryNode(node) ? undefined : onRemovePort}
          />
        </>
      )}
    </aside>
  )
}

type WorkflowNodeSkillsEditorProps = {
  readonly skills: readonly SkillRef[]
  readonly disabled: boolean
  readonly onChange: (skills: readonly SkillRef[]) => void
}

const WorkflowNodeSkillsEditor = ({
  skills,
  disabled,
  onChange,
}: WorkflowNodeSkillsEditorProps) => {
  const library = useCapabilityLibrary()
  const capabilities = library.status === 'ready' ? library.items : []

  return (
    <div className="flex flex-col gap-3">
      <div className="flex items-center justify-between gap-3">
        <p className="text-xs tracking-[0.16em] text-muted uppercase">Skills</p>
        <button
          type="button"
          disabled={disabled}
          onClick={() => onChange([...skills, { capabilityId: '' }])}
          className="text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          Add
        </button>
      </div>
      {library.status === 'loading' ? <p className="text-sm text-muted">Loading capabilities…</p> : null}
      {library.status === 'error' ? <p className="text-sm text-signal">{library.message}</p> : null}
      {skills.length === 0 ? <p className="text-sm text-muted">None</p> : null}
      {skills.map((skill, index) => (
        <SkillRefRow
          key={`${skill.capabilityId}-${index}`}
          skill={skill}
          capabilities={capabilities}
          disabled={disabled || library.status !== 'ready'}
          onChange={(next) =>
            onChange(skills.map((candidate, candidateIndex) => (candidateIndex === index ? next : candidate)))
          }
          onRemove={() => onChange(skills.filter((_, candidateIndex) => candidateIndex !== index))}
        />
      ))}
    </div>
  )
}

type SkillRefRowProps = {
  readonly skill: SkillRef
  readonly capabilities: readonly CapabilitySummary[]
  readonly disabled: boolean
  readonly onChange: (skill: SkillRef) => void
  readonly onRemove: () => void
}

const SkillRefRow = ({
  skill,
  capabilities,
  disabled,
  onChange,
  onRemove,
}: SkillRefRowProps) => {
  const { versions, error: versionsError } = useSkillVersions(skill.capabilityId)

  const selectedCapability = capabilities.find((item) => item.id === skill.capabilityId)

  return (
    <div className="flex flex-col gap-2 border border-line px-3 py-3">
      <div className="flex items-center justify-between gap-2">
        <label className="flex w-full flex-col gap-1">
          <span className="text-xs tracking-[0.16em] text-muted uppercase">Capability</span>
          <select
            value={skill.capabilityId}
            disabled={disabled}
            onChange={(event) =>
              onChange({
                capabilityId: event.target.value,
              })
            }
            className="border border-line bg-ink px-2 py-1 text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50"
          >
            <option value="">Select capability</option>
            {capabilities.map((capability) => (
              <option key={capability.id} value={capability.id}>
                {capability.name}
                {capability.hasPublishedSkill ? '' : ' (never published)'}
              </option>
            ))}
          </select>
        </label>
        <button
          type="button"
          disabled={disabled}
          onClick={onRemove}
          className="shrink-0 self-end text-xs text-muted uppercase disabled:opacity-50"
        >
          Remove
        </button>
      </div>
      <label className="flex flex-col gap-1">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Skill version</span>
        <select
          value={skill.skillVersionId ?? ''}
          disabled={disabled || skill.capabilityId === ''}
          onChange={(event) =>
            onChange({
              capabilityId: skill.capabilityId,
              ...(event.target.value ? { skillVersionId: event.target.value } : {}),
            })
          }
          className="border border-line bg-ink px-2 py-1 text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        >
          <option value="">Latest published</option>
          {versions.map((version) => (
            <option key={version.versionId} value={version.versionId}>
              Skill {version.versionId.slice(0, 8)} · {version.recordedAt}
            </option>
          ))}
        </select>
      </label>
      {selectedCapability && !selectedCapability.hasPublishedSkill ? (
        <p className="text-xs text-muted">This capability has never published a skill.</p>
      ) : null}
      {versionsError ? <p className="text-sm text-signal">{versionsError}</p> : null}
    </div>
  )
}

const useSkillVersions = (capabilityId: string) => {
  const [versions, setVersions] = useState<readonly SkillVersionSummary[]>([])
  const [error, setError] = useState<string | null>(null)
  const [reloadToken, setReloadToken] = useState(0)

  useEffect(() => {
    if (capabilityId === '') {
      setVersions([])
      setError(null)
      return
    }
    let cancelled = false
    void (async () => {
      try {
        const items = await listSkillVersions(capabilityId)
        if (!cancelled) {
          setVersions(items)
          setError(null)
        }
      } catch (caught) {
        if (!cancelled) {
          setVersions([])
          setError(caught instanceof Error ? caught.message : 'Failed to load skill versions')
        }
      }
    })()
    return () => {
      cancelled = true
    }
  }, [capabilityId, reloadToken])

  return {
    versions,
    error,
    reload: async () => {
      setReloadToken((token) => token + 1)
    },
  }
}

type HarnessPrimarySkillEditorProps = {
  readonly primarySkill: SkillRef | null
  readonly nodeName: string
  readonly disabled: boolean
  readonly onChange: (primarySkill: SkillRef | null) => void
}

/**
 * The node's main prompt. The primary skill's SKILL.md is the agent's primary
 * instructions and its `ask` is the node's goal summary. Edits happen on the
 * skill page, which hosts the AI chat editor.
 */
const HarnessPrimarySkillEditor = ({
  primarySkill,
  nodeName,
  disabled,
  onChange,
}: HarnessPrimarySkillEditorProps) => {
  const library = useCapabilityLibrary()
  const capabilities = library.status === 'ready' ? library.items : []

  return (
    <div className="flex flex-col gap-3">
      <p className="text-xs tracking-[0.16em] text-muted uppercase">Primary skill</p>
      {library.status === 'error' ? <p className="text-sm text-signal">{library.message}</p> : null}
      {primarySkill ? (
        <PrimarySkillCard
          key={primarySkill.capabilityId}
          skill={primarySkill}
          disabled={disabled}
          onChange={onChange}
        />
      ) : (
        <PrimarySkillPicker
          nodeName={nodeName}
          capabilities={capabilities}
          disabled={disabled || library.status !== 'ready'}
          onChoose={onChange}
        />
      )}
    </div>
  )
}

type PrimarySkillPickerProps = {
  readonly nodeName: string
  readonly capabilities: readonly CapabilitySummary[]
  readonly disabled: boolean
  readonly onChoose: (primarySkill: SkillRef) => void
}

const PrimarySkillPicker = ({ nodeName, capabilities, disabled, onChoose }: PrimarySkillPickerProps) => {
  const [name, setName] = useState(nodeName)
  const [goal, setGoal] = useState('')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const create = async () => {
    setSaving(true)
    setError(null)
    const id = crypto.randomUUID()
    const ask = goal.trim()
    try {
      await createCapability({ id, name: name.trim(), ask })
      // Harness runs need a published skill version; capability create alone is not enough.
      await saveDerivedSkill({ id, markdown: seedSkillMarkdown(ask) })
      await publishSkill({ id })
      onChoose({ capabilityId: id })
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : 'Failed to create primary skill')
    } finally {
      setSaving(false)
    }
  }

  const inputClass =
    'border border-line bg-ink px-2 py-1 text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50'

  return (
    <div className="flex flex-col gap-3 border border-line px-3 py-3">
      <p className="text-sm text-muted">No primary skill. Pick an existing capability or create one.</p>
      <label className="flex flex-col gap-1">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Existing capability</span>
        <select
          value=""
          disabled={disabled || capabilities.length === 0}
          onChange={(event) => {
            if (event.target.value) {
              onChoose({ capabilityId: event.target.value })
            }
          }}
          className={inputClass}
        >
          <option value="">Select capability</option>
          {capabilities.map((capability) => (
            <option key={capability.id} value={capability.id}>
              {capability.name}
              {capability.hasPublishedSkill ? '' : ' (never published)'}
            </option>
          ))}
        </select>
      </label>
      <p className="text-xs tracking-[0.16em] text-muted uppercase">Or create one</p>
      <label className="flex flex-col gap-1">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Name</span>
        <input
          value={name}
          disabled={disabled || saving}
          onChange={(event) => setName(event.target.value)}
          className={inputClass}
        />
      </label>
      <label className="flex flex-col gap-1">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Goal</span>
        <textarea
          value={goal}
          disabled={disabled || saving}
          placeholder="What should this node accomplish?"
          onChange={(event) => setGoal(event.target.value)}
          rows={3}
          className={inputClass}
        />
      </label>
      <button
        type="button"
        disabled={disabled || saving || name.trim() === '' || goal.trim() === ''}
        onClick={() => void create()}
        className="self-start text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
      >
        {saving ? 'Creating…' : 'Create primary skill'}
      </button>
      {error ? <p className="text-sm text-signal">{error}</p> : null}
    </div>
  )
}

type PrimarySkillCardProps = {
  readonly skill: SkillRef
  readonly disabled: boolean
  readonly onChange: (primarySkill: SkillRef | null) => void
}

const PrimarySkillCard = ({ skill, disabled, onChange }: PrimarySkillCardProps) => {
  const [detail, setDetail] = useState<CapabilityDetail | null>(null)
  const [detailError, setDetailError] = useState<string | null>(null)
  const [publishing, setPublishing] = useState(false)
  const { versions, error: versionsError, reload: reloadVersions } = useSkillVersions(
    skill.capabilityId,
  )

  const reloadDetail = async () => {
    const next = await getCapability(skill.capabilityId)
    setDetail(next)
    setDetailError(null)
    return next
  }

  useEffect(() => {
    let cancelled = false
    void (async () => {
      try {
        const next = await getCapability(skill.capabilityId)
        if (!cancelled) {
          setDetail(next)
          setDetailError(null)
        }
      } catch (caught) {
        if (!cancelled) {
          setDetailError(caught instanceof Error ? caught.message : 'Failed to load primary skill')
        }
      }
    })()
    return () => {
      cancelled = true
    }
  }, [skill.capabilityId])

  const publishFromGoal = async () => {
    if (!detail) {
      return
    }
    setPublishing(true)
    setDetailError(null)
    try {
      if (detail.currentSkillVersionId === null || detail.hasUnsavedSkillDraft) {
        await saveDerivedSkill({
          id: skill.capabilityId,
          markdown: seedSkillMarkdown(detail.ask),
        })
      }
      await publishSkill({ id: skill.capabilityId })
      await reloadDetail()
      await reloadVersions()
    } catch (caught) {
      setDetailError(caught instanceof Error ? caught.message : 'Failed to publish primary skill')
    } finally {
      setPublishing(false)
    }
  }

  return (
    <div className="flex flex-col gap-3 border border-line px-3 py-3">
      <div className="flex items-start justify-between gap-2">
        <p className="text-sm text-fg">{detail?.name ?? skill.capabilityId}</p>
        <button
          type="button"
          disabled={disabled}
          onClick={() => onChange(null)}
          className="shrink-0 text-xs text-muted uppercase disabled:opacity-50"
        >
          Remove
        </button>
      </div>
      {detail ? (
        <div className="flex flex-col gap-1">
          <span className="text-xs tracking-[0.16em] text-muted uppercase">Goal</span>
          <p className="whitespace-pre-wrap text-sm text-fg">{detail.ask || 'No goal set.'}</p>
        </div>
      ) : null}
      {detail && !detail.hasPublishedSkill ? (
        <div className="flex flex-col gap-2">
          <p className="text-xs text-signal">
            Not published. Publish from this goal, or open the skill page to derive a fuller prompt.
          </p>
          <button
            type="button"
            disabled={disabled || publishing || !detail.ask.trim()}
            onClick={() => void publishFromGoal()}
            className="self-start text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
          >
            {publishing ? 'Publishing…' : 'Publish from goal'}
          </button>
        </div>
      ) : null}
      <label className="flex flex-col gap-1">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Skill version</span>
        <select
          value={skill.skillVersionId ?? ''}
          disabled={disabled}
          onChange={(event) =>
            onChange({
              capabilityId: skill.capabilityId,
              ...(event.target.value ? { skillVersionId: event.target.value } : {}),
            })
          }
          className="border border-line bg-ink px-2 py-1 text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        >
          <option value="">Latest published</option>
          {versions.map((version) => (
            <option key={version.versionId} value={version.versionId}>
              Skill {version.versionId.slice(0, 8)} · {version.recordedAt}
            </option>
          ))}
        </select>
      </label>
      <a
        href={`/skills/${skill.capabilityId}`}
        target="_blank"
        rel="noreferrer"
        className="self-start text-xs tracking-[0.16em] text-signal uppercase"
      >
        Edit prompt
      </a>
      {detailError ? <p className="text-sm text-signal">{detailError}</p> : null}
      {versionsError ? <p className="text-sm text-signal">{versionsError}</p> : null}
    </div>
  )
}

/** Matches server SkillAgreementDraft for ask-only capabilities. */
const seedSkillMarkdown = (ask: string): string => `# Skill\n\n${ask.trim()}\n`

type PortListProps = {
  readonly title: string
  readonly ports: readonly WorkflowPort[]
  readonly disabled: boolean
  readonly schemaDrafts: Readonly<Record<string, string>>
  readonly onAdd?: () => void
  readonly onChange: (portId: string, patch: Partial<WorkflowPort>) => void
  readonly onSchemaDraftChange: (portId: string, text: string) => void
  readonly onRemove?: (portId: string) => void
}

const PortList = ({
  title,
  ports,
  disabled,
  schemaDrafts,
  onAdd,
  onChange,
  onSchemaDraftChange,
  onRemove,
}: PortListProps) => (
  <div className="flex flex-col gap-3">
    <div className="flex items-center justify-between gap-3">
      <p className="text-xs tracking-[0.16em] text-muted uppercase">{title}</p>
      {onAdd ? (
        <button
          type="button"
          disabled={disabled}
          onClick={onAdd}
          className="text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
        >
          Add
        </button>
      ) : null}
    </div>
    {ports.length === 0 ? <p className="text-sm text-muted">None</p> : null}
    {ports.map((port) => {
      const draft = schemaDrafts[port.id]
      const value = draft ?? schemaText(port.schema)
      return (
        <div key={port.id} className="flex flex-col gap-2 border border-line px-3 py-3">
          <div className="flex items-center justify-between gap-2">
            <input
              value={port.name}
              disabled={disabled}
              onChange={(event) => onChange(port.id, { name: event.target.value })}
              className="w-full border border-line bg-ink px-2 py-1 text-sm text-fg outline-none focus:border-signal-dim disabled:opacity-50"
            />
            {onRemove ? (
              <button
                type="button"
                disabled={disabled}
                onClick={() => onRemove(port.id)}
                className="shrink-0 text-xs text-muted uppercase disabled:opacity-50"
              >
                Remove
              </button>
            ) : null}
          </div>
          <textarea
            value={value}
            disabled={disabled}
            spellCheck={false}
            onChange={(event) => {
              const text = event.target.value
              onSchemaDraftChange(port.id, text)
              try {
                const minified = normalizeTypeScript(text)
                onChange(port.id, { schema: minified })
                onSchemaDraftChange(port.id, prettyTypeScript(minified))
              } catch {
                // Keep the draft until the TypeScript type parses.
              }
            }}
            rows={5}
            className="border border-line bg-ink px-2 py-1 font-mono text-xs text-fg outline-none focus:border-signal-dim disabled:opacity-50"
          />
        </div>
      )
    })}
  </div>
)

const readInputSchema = (node: WorkflowNode | null): string => {
  if (!node || !isWorkItemInputNode(node)) {
    return 'unknown'
  }
  const spec = node.definition?.spec
  if (spec && typeof spec === 'object' && !Array.isArray(spec) && 'inputSchema' in spec) {
    try {
      return coerceToTypeScript((spec as { inputSchema: unknown }).inputSchema)
    } catch {
      return 'unknown'
    }
  }
  return 'unknown'
}

const schemaText = (schema: string): string => {
  try {
    return prettyTypeScript(coerceToTypeScript(schema))
  } catch {
    return schema
  }
}

const readSkillsFromDefinition = (definition: {
  readonly style: string | null
  readonly spec: unknown
}): readonly SkillRef[] =>
  definition.style === 'harness' ? readHarnessSpec(definition.spec).skills : []
