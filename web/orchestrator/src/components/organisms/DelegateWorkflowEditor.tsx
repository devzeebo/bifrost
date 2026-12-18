import type { ComponentProps } from 'react'
import {
  createExecuteWorkflowNode,
  delegateDrawingOperations,
} from '../../delegateWorkflows/drawing'
import { DelegateWorkflowNodePanel } from './DelegateWorkflowNodePanel'
import { WorkflowEditor, type EditorNodePanelProps, type EditorToolbarAction } from './WorkflowEditor'

type DelegateWorkflowEditorProps = Omit<
  ComponentProps<typeof WorkflowEditor>,
  'nameLabel' | 'toolbar' | 'operations' | 'renderNodePanel'
>

const delegateToolbar = (): readonly EditorToolbarAction[] => [
  { label: 'Add execute workflow', create: createExecuteWorkflowNode },
]

const renderDelegateNodePanel = (props: EditorNodePanelProps) => <DelegateWorkflowNodePanel {...props} />

/** The workflow editor restricted to work item, execute workflow, and output nodes. */
export const DelegateWorkflowEditor = (props: DelegateWorkflowEditorProps) => (
  <WorkflowEditor
    {...props}
    nameLabel="Delegate workflow name"
    toolbar={delegateToolbar}
    operations={delegateDrawingOperations}
    renderNodePanel={renderDelegateNodePanel}
  />
)
