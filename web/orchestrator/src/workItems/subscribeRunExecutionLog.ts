import { TrackedWorkItemError } from './parse'

export type RunExecutionLogStream = 'stdout' | 'stderr' | 'transcript'

export type RunExecutionLogChunkFrame = {
  readonly type: 'chunk'
  readonly chunk: {
    readonly runId: string
    readonly workItemId: string
    readonly workerId: string
    readonly stream: string
    readonly sequence: number
    readonly text: string
    readonly at?: string
    readonly backlog?: boolean
  }
}

export type RunExecutionLogEndedFrame = {
  readonly type: 'ended'
  readonly ended: {
    readonly runId: string
    readonly workItemId: string
    readonly workerId: string
    readonly at?: string
  }
}

export type RunExecutionLogFrame = RunExecutionLogChunkFrame | RunExecutionLogEndedFrame

export type RunExecutionLogHandlers = {
  readonly onFrame: (frame: RunExecutionLogFrame) => void
  readonly onError?: (error: Error) => void
  readonly onClose?: () => void
}

export type RunExecutionLogSubscription = {
  readonly close: () => void
}

const wsUrlForRun = (runId: string): string => {
  const protocol = window.location.protocol === 'https:' ? 'wss:' : 'ws:'
  return `${protocol}//${window.location.host}/runs/${runId}/execution-log`
}

export const subscribeRunExecutionLog = (
  runId: string,
  handlers: RunExecutionLogHandlers,
): RunExecutionLogSubscription => {
  let socket: WebSocket | null = null
  let closed = false
  let attempt = 0
  let reconnectTimer: ReturnType<typeof setTimeout> | null = null

  const clearReconnect = () => {
    if (reconnectTimer !== null) {
      clearTimeout(reconnectTimer)
      reconnectTimer = null
    }
  }

  const connect = () => {
    if (closed) {
      return
    }
    socket = new WebSocket(wsUrlForRun(runId))
    socket.addEventListener('open', () => {
      attempt = 0
    })
    socket.addEventListener('message', (event) => {
      if (typeof event.data !== 'string') {
        return
      }
      try {
        const parsed = JSON.parse(event.data) as RunExecutionLogFrame
        if (parsed.type === 'chunk' || parsed.type === 'ended') {
          handlers.onFrame(parsed)
        }
      } catch (error) {
        handlers.onError?.(
          error instanceof Error ? error : new TrackedWorkItemError('Invalid log frame'),
        )
      }
    })
    socket.addEventListener('error', () => {
      handlers.onError?.(new TrackedWorkItemError('Live log socket error'))
    })
    socket.addEventListener('close', () => {
      handlers.onClose?.()
      if (closed) {
        return
      }
      attempt += 1
      const delay = Math.min(8_000, 500 * 2 ** Math.min(attempt, 4))
      clearReconnect()
      reconnectTimer = setTimeout(connect, delay)
    })
  }

  connect()

  return {
    close: () => {
      closed = true
      clearReconnect()
      socket?.close()
      socket = null
    },
  }
}
