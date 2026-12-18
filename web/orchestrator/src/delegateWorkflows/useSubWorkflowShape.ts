import { useEffect, useState } from 'react'
import { workflowApi } from '../workflows/api'
import { readSubWorkflowShape, type SubWorkflowShape } from './drawing'

export type SubWorkflowShapeState =
  | { readonly status: 'none' }
  | { readonly status: 'loading' }
  | { readonly status: 'error'; readonly message: string }
  | { readonly status: 'ready'; readonly shape: SubWorkflowShape }

/** Loads the input/output types of the workflow an execute-workflow node runs (published, else head). */
export const useSubWorkflowShape = (workflowId: string | null): SubWorkflowShapeState => {
  const [state, setState] = useState<SubWorkflowShapeState>({ status: 'none' })

  useEffect(() => {
    if (workflowId === null) {
      setState({ status: 'none' })
      return
    }
    let cancelled = false
    setState({ status: 'loading' })
    void workflowApi
      .get(workflowId)
      .then((detail) => {
        if (!cancelled) {
          setState({ status: 'ready', shape: readSubWorkflowShape(detail) })
        }
      })
      .catch((error: unknown) => {
        if (!cancelled) {
          setState({
            status: 'error',
            message: error instanceof Error ? error.message : 'Could not load workflow',
          })
        }
      })
    return () => {
      cancelled = true
    }
  }, [workflowId])

  return state
}
