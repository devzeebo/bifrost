import { useCallback, useEffect, useState } from 'react'
import { type DrawingApi, workflowApi } from './api'
import type { WorkflowVersionList } from './types'

type VersionsState =
  | { readonly status: 'loading' }
  | { readonly status: 'error'; readonly message: string }
  | {
      readonly status: 'ready'
      readonly versions: WorkflowVersionList
      readonly busy: boolean
      readonly actionError: string | null
    }

type VersionsControls = {
  readonly publish: (versionId: string) => Promise<void>
  readonly sync: () => Promise<void>
}

/** Loads the version history of a workflow; `reloadKey` changes trigger a refresh (e.g. after a save). */
export const useWorkflowVersions = (
  workflowId: string,
  reloadKey: unknown,
  api: DrawingApi = workflowApi,
): { readonly state: VersionsState } & VersionsControls => {
  const [state, setState] = useState<VersionsState>({ status: 'loading' })

  const load = useCallback(
    async (isCancelled: () => boolean) => {
      try {
        const versions = await api.listVersions(workflowId)
        if (!isCancelled()) {
          setState({ status: 'ready', versions, busy: false, actionError: null })
        }
      } catch (error) {
        if (!isCancelled()) {
          setState({
            status: 'error',
            message: error instanceof Error ? error.message : 'Could not load versions',
          })
        }
      }
    },
    [api, workflowId],
  )

  useEffect(() => {
    let cancelled = false
    void load(() => cancelled)
    return () => {
      cancelled = true
    }
  }, [load, reloadKey])

  const act = async (action: () => Promise<void>) => {
    if (state.status !== 'ready' || state.busy) {
      return
    }
    const ready = state
    setState({ ...ready, busy: true, actionError: null })
    try {
      await action()
      await load(() => false)
    } catch (error) {
      setState({
        ...ready,
        busy: false,
        actionError: error instanceof Error ? error.message : 'Action failed',
      })
    }
  }

  return {
    state,
    publish: (versionId) => act(() => api.publish(workflowId, versionId)),
    sync: () => act(() => api.sync(workflowId)),
  }
}
