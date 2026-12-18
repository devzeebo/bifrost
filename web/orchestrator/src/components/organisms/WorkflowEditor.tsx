import { useEffect, useState, type ReactNode } from 'react'
import { useBlocker } from '@tanstack/react-router'
import {
  addConnection,
  createBlankNode,
  createGateNode,
  createRetryNode,
  createWorkflowOutputNode,
  isWorkflowOutputNode,
  moveNode,
  removeConnection,
  removeNode,
  removePort,
  syncInheritedPortSchemas,
  upsertNode,
  type DrawingOperations,
} from '../../workflows/drawing'
import type { WorkflowDrawing, WorkflowNode } from '../../workflows/types'
import { ConfirmDialog } from '../molecules/ConfirmDialog'
import { WorkflowCanvas } from './WorkflowCanvas'
import { WorkflowNodePanel } from './WorkflowNodePanel'
import { WorkflowSaveConflictDialog } from './WorkflowSaveConflictDialog'

export type EditorToolbarAction = {
  readonly label: string
  readonly create: (position: { readonly x: number; readonly y: number }) => WorkflowNode
}

export type EditorNodePanelProps = {
  readonly node: WorkflowNode | null
  readonly drawing: WorkflowDrawing
  readonly disabled: boolean
  readonly onDraftDirty: (dirty: boolean) => void
  readonly onChange: (node: WorkflowNode) => void
  readonly onRemovePort: (portId: string) => void
  readonly onDelete: (nodeId: string) => void
}

export const workflowDrawingOperations: DrawingOperations = {
  upsertNode: (drawing, node) => syncInheritedPortSchemas(upsertNode(drawing, node)),
  removeNode,
  removePort,
  addConnection,
  removeConnection,
}

const workflowToolbar = (drawing: WorkflowDrawing): readonly EditorToolbarAction[] => [
  { label: 'Add node', create: (position) => createBlankNode(position) },
  { label: 'Add gate', create: (position) => createGateNode(position) },
  { label: 'Add retry', create: (position) => createRetryNode(position) },
  // Workflows saved before the output node existed can opt in; new drawings are seeded with one.
  ...(drawing.nodes.some(isWorkflowOutputNode)
    ? []
    : [{ label: 'Add output', create: createWorkflowOutputNode }]),
]

const renderWorkflowNodePanel = (props: EditorNodePanelProps) => (
  <WorkflowNodePanel
    node={props.node}
    disabled={props.disabled}
    onDraftDirty={props.onDraftDirty}
    onChange={props.onChange}
    onRemovePort={props.onRemovePort}
    onDelete={props.onDelete}
  />
)

type WorkflowEditorProps = {
  readonly drawing: WorkflowDrawing
  readonly dirty: boolean
  readonly saving: boolean
  readonly refusalMessage: string | null
  readonly highlight: {
    readonly connectionIds: readonly string[]
    readonly nodeIds: readonly string[]
    readonly message: string
  } | null
  readonly conflictOpen: boolean
  readonly saveError: string | null
  readonly exists: boolean
  /** Version history and publishing controls, shown for workflows that exist in a repository. */
  readonly versionPanel?: ReactNode
  /** Where to commit a workflow that does not exist yet; shown instead of version history. */
  readonly sourcePanel?: ReactNode
  readonly onChangeDrawing: (updater: (current: WorkflowDrawing) => WorkflowDrawing) => void
  readonly onChangeName: (name: string) => void
  readonly onSave: () => Promise<boolean>
  readonly onOverwrite: () => Promise<boolean>
  readonly onDiscardRemote: () => Promise<void>
  readonly onDismissConflict: () => void
  readonly nameLabel?: string
  readonly toolbar?: (drawing: WorkflowDrawing) => readonly EditorToolbarAction[]
  readonly operations?: DrawingOperations
  readonly renderNodePanel?: (props: EditorNodePanelProps) => ReactNode
}

export const WorkflowEditor = ({
  drawing,
  dirty,
  saving,
  refusalMessage,
  highlight,
  conflictOpen,
  saveError,
  exists,
  versionPanel,
  sourcePanel,
  onChangeDrawing,
  onChangeName,
  onSave,
  onOverwrite,
  onDiscardRemote,
  onDismissConflict,
  nameLabel = 'Workflow name',
  toolbar = workflowToolbar,
  operations = workflowDrawingOperations,
  renderNodePanel = renderWorkflowNodePanel,
}: WorkflowEditorProps) => {
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null)
  const [draftDirty, setDraftDirty] = useState(false)
  const selectedNode =
    drawing.nodes.find((node) => node.id === selectedNodeId) ?? null
  const leaveDirty = dirty || draftDirty

  const { proceed, reset, status } = useBlocker({
    shouldBlockFn: () => leaveDirty,
    withResolver: true,
    enableBeforeUnload: leaveDirty,
  })

  const deleteNode = (nodeId: string) => {
    onChangeDrawing((current) => {
      const next = operations.removeNode(current, nodeId)
      if (next === current) {
        return current
      }
      setSelectedNodeId(null)
      return next
    })
  }

  useEffect(() => {
    if (!selectedNodeId || saving) {
      return
    }

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== 'Delete' && event.key !== 'Backspace') {
        return
      }
      if (isEditableTarget(event.target)) {
        return
      }
      event.preventDefault()
      onChangeDrawing((current) => {
        const next = operations.removeNode(current, selectedNodeId)
        if (next === current) {
          return current
        }
        setSelectedNodeId(null)
        return next
      })
    }

    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [selectedNodeId, saving, onChangeDrawing, operations])

  const updateSelected = (node: WorkflowNode) => {
    onChangeDrawing((current) => operations.upsertNode(current, node))
  }

  return (
    <div className="flex h-full min-h-0 flex-col gap-3 overflow-hidden">
      <div className="flex shrink-0 flex-col gap-2">
        <div className="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
          <label className="flex min-w-0 flex-1 flex-col gap-2">
            <span className="text-xs tracking-[0.16em] text-muted uppercase">
              {nameLabel}
              {leaveDirty ? <span className="ml-1 font-bold text-signal">*</span> : null}
            </span>
            <input
              value={drawing.name}
              disabled={saving}
              onChange={(event) => onChangeName(event.target.value)}
              className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
            />
          </label>
          <div className="flex flex-wrap gap-2">
            {toolbar(drawing).map((action) => (
              <button
                key={action.label}
                type="button"
                disabled={saving}
                onClick={() => {
                  const node = action.create({
                    x: 80 + drawing.nodes.length * 24,
                    y: 80 + drawing.nodes.length * 16,
                  })
                  onChangeDrawing((current) => operations.upsertNode(current, node))
                  setSelectedNodeId(node.id)
                }}
                className="h-10 border border-line px-4 text-xs tracking-[0.16em] text-fg uppercase disabled:opacity-50"
              >
                {action.label}
              </button>
            ))}
            <button
              type="button"
              disabled={saving || !leaveDirty}
              onClick={() => void onSave()}
              className="h-10 border border-signal-dim px-4 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
            >
              {saving ? 'Saving…' : exists ? 'Save' : 'Create'}
            </button>
          </div>
        </div>

        {sourcePanel ? <div className="border border-line bg-surface px-4 py-3">{sourcePanel}</div> : null}

        {versionPanel ? (
          <details className="border border-line bg-surface">
            <summary className="cursor-pointer px-4 py-2 text-xs tracking-[0.16em] text-muted uppercase">
              Versions &amp; publishing
            </summary>
            <div className="max-h-64 overflow-y-auto border-t border-line">{versionPanel}</div>
          </details>
        ) : null}

        {saveError && !conflictOpen ? <p className="text-sm text-signal">{saveError}</p> : null}
        {refusalMessage ? <p className="text-sm text-signal">{refusalMessage}</p> : null}
      </div>

      <div className="grid min-h-0 flex-1 grid-cols-1 overflow-hidden lg:grid-cols-[minmax(0,1fr)_20rem]">
        <WorkflowCanvas
          drawing={drawing}
          selectedNodeId={selectedNodeId}
          highlight={highlight}
          disabled={saving}
          onSelectNode={setSelectedNodeId}
          onMoveNode={(nodeId, x, y) =>
            onChangeDrawing((current) => moveNode(current, nodeId, x, y))
          }
          onConnect={(outputPortId, inputPortId) =>
            onChangeDrawing((current) => operations.addConnection(current, outputPortId, inputPortId))
          }
          onRemoveConnection={(connectionId) =>
            onChangeDrawing((current) => operations.removeConnection(current, connectionId))
          }
        />
        {renderNodePanel({
          node: selectedNode,
          drawing,
          disabled: saving,
          onDraftDirty: setDraftDirty,
          onChange: updateSelected,
          onRemovePort: (portId) => {
            if (!selectedNodeId) {
              return
            }
            onChangeDrawing((current) => operations.removePort(current, selectedNodeId, portId))
          },
          onDelete: deleteNode,
        })}
      </div>

      {conflictOpen ? (
        <WorkflowSaveConflictDialog
          message={saveError ?? 'Workflow changed since it was opened.'}
          busy={saving}
          onOverwrite={() => void onOverwrite()}
          onDiscard={() => void onDiscardRemote()}
          onCancel={onDismissConflict}
        />
      ) : null}
      {status === 'blocked' ? (
        <ConfirmDialog
          title="Leave editor"
          message="You have an unsaved drawing. Leave anyway?"
          confirmLabel="Leave"
          cancelLabel="Stay"
          danger
          onConfirm={proceed}
          onCancel={reset}
        />
      ) : null}
    </div>
  )
}

const isEditableTarget = (target: EventTarget | null): boolean => {
  if (!(target instanceof HTMLElement)) {
    return false
  }
  if (target.isContentEditable) {
    return true
  }
  const tag = target.tagName
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT'
}
