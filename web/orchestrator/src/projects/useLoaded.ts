import { useCallback, useEffect, useState } from 'react'

export type Loaded<T> =
  | { readonly status: 'loading' }
  | { readonly status: 'error'; readonly message: string }
  | { readonly status: 'ready'; readonly value: T }

/** Loads a value whenever `key` changes, and again on `reload`. Failed loads surface their message. */
export const useLoaded = <T>(
  load: () => Promise<T>,
  key: string,
  fallbackMessage: string,
): { readonly state: Loaded<T>; readonly reload: () => void } => {
  const [state, setState] = useState<Loaded<T>>({ status: 'loading' })
  const [version, setVersion] = useState(0)

  useEffect(() => {
    let cancelled = false
    void (async () => {
      try {
        const value = await load()
        if (!cancelled) {
          setState({ status: 'ready', value })
        }
      } catch (error) {
        if (!cancelled) {
          setState({
            status: 'error',
            message: error instanceof Error ? error.message : fallbackMessage,
          })
        }
      }
    })()
    return () => {
      cancelled = true
    }
    // `load` is recreated every render; `key` and `version` decide when to reload.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, version])

  const reload = useCallback(() => setVersion((current) => current + 1), [])
  return { state, reload }
}
