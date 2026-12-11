import { useEffect, useState, type ReactNode } from 'react'
import { useBlocker } from '@tanstack/react-router'
import {
  addConnection,
  createBlankNode,
  createGateNode,
  createRetryNode,
  moveNode,
  removeConnection,
  removeNode,
  removePort,
  upsertNode,
} from '../../workflows/drawing'
import type { WorkflowDrawing, WorkflowNode } from '../../workflows/types'
import { ConfirmDialog } from '../molecules/ConfirmDialog'
import { WorkflowCanvas } from './WorkflowCanvas'
import { WorkflowNodePanel } from './WorkflowNodePanel'
import { WorkflowSaveConflictDialog } from './WorkflowSaveConflictDialog'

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
      const next = removeNode(current, nodeId)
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
        const next = removeNode(current, selectedNodeId)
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
  }, [selectedNodeId, saving, onChangeDrawing])

  const updateSelected = (node: WorkflowNode) => {
    onChangeDrawing((current) => upsertNode(current, node))
  }

  return (
    <div className="flex h-full min-h-0 flex-col gap-3 overflow-hidden">
      <div className="flex shrink-0 flex-col gap-2">
        <div className="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
          <label className="flex min-w-0 flex-1 flex-col gap-2">
            <span className="text-xs tracking-[0.16em] text-muted uppercase">
              Workflow name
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
            <button
              type="button"
              disabled={saving}
              onClick={() => {
                const node = createBlankNode({
                  x: 80 + drawing.nodes.length * 24,
                  y: 80 + drawing.nodes.length * 16,
                })
                onChangeDrawing((current) => upsertNode(current, node))
                setSelectedNodeId(node.id)
              }}
              className="h-10 border border-line px-4 text-xs tracking-[0.16em] text-fg uppercase disabled:opacity-50"
            >
              Add node
            </button>
            <button
              type="button"
              disabled={saving}
              onClick={() => {
                const node = createGateNode({
                  x: 80 + drawing.nodes.length * 24,
                  y: 80 + drawing.nodes.length * 16,
                })
                onChangeDrawing((current) => upsertNode(current, node))
                setSelectedNodeId(node.id)
              }}
              className="h-10 border border-line px-4 text-xs tracking-[0.16em] text-fg uppercase disabled:opacity-50"
            >
              Add gate
            </button>
            <button
              type="button"
              disabled={saving}
              onClick={() => {
                const node = createRetryNode({
                  x: 80 + drawing.nodes.length * 24,
                  y: 80 + drawing.nodes.length * 16,
                })
                onChangeDrawing((current) => upsertNode(current, node))
                setSelectedNodeId(node.id)
              }}
              className="h-10 border border-line px-4 text-xs tracking-[0.16em] text-fg uppercase disabled:opacity-50"
            >
              Add retry
            </button>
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
            onChangeDrawing((current) => addConnection(current, outputPortId, inputPortId))
          }
          onRemoveConnection={(connectionId) =>
            onChangeDrawing((current) => removeConnection(current, connectionId))
          }
        />
        <WorkflowNodePanel
          node={selectedNode}
          disabled={saving}
          onDraftDirty={setDraftDirty}
          onChange={updateSelected}
          onRemovePort={(portId) => {
            if (!selectedNodeId) {
              return
            }
            onChangeDrawing((current) => removePort(current, selectedNodeId, portId))
          }}
          onDelete={deleteNode}
        />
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
