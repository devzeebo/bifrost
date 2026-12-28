import { useEffect, useState } from 'react'
import {
  appendTranscriptText,
  createTranscriptParseState,
  type TranscriptParseState,
} from './parseTranscriptTurns'
import { fetchRun } from './runs'
import { subscribeRunExecutionLog } from './subscribeRunExecutionLog'

export type ExecutionLogBuffers = {
  readonly stdout: string
  readonly stderr: string
  readonly transcript: TranscriptParseState
}

export type ExecutionLogStatus = 'connecting' | 'live' | 'ended' | 'error'

export type RunExecutionLogState = {
  readonly buffers: ExecutionLogBuffers
  readonly status: ExecutionLogStatus
  readonly error: string | null
}

const emptyBuffers = (): ExecutionLogBuffers => ({
  stdout: '',
  stderr: '',
  transcript: createTranscriptParseState(),
})

export const useRunExecutionLog = (runId: string, active: boolean): RunExecutionLogState => {
  const [buffers, setBuffers] = useState<ExecutionLogBuffers>(emptyBuffers)
  const [status, setStatus] = useState<ExecutionLogStatus>('connecting')
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let cancelled = false
    setBuffers(emptyBuffers())
    setStatus('connecting')
    setError(null)

    if (!active) {
      void fetchRun(runId)
        .then((detail) => {
          if (cancelled) {
            return
          }
          const execution = detail.execution
          setBuffers({
            stdout: execution?.stdout ?? '',
            stderr: execution?.stderr ?? '',
            transcript: appendTranscriptText(
              createTranscriptParseState(),
              execution?.transcript ? `${execution.transcript}\n` : '',
            ),
          })
          setStatus('ended')
        })
        .catch((err: unknown) => {
          if (!cancelled) {
            setError(err instanceof Error ? err.message : 'Failed to load run')
            setStatus('error')
          }
        })
      return () => {
        cancelled = true
      }
    }

    const sub = subscribeRunExecutionLog(runId, {
      onFrame: (frame) => {
        if (cancelled) {
          return
        }
        if (frame.type === 'ended') {
          setStatus('ended')
          return
        }
        setStatus('live')
        const { stream, text, backlog } = frame.chunk
        setBuffers((prev) => {
          if (stream === 'stdout') {
            return { ...prev, stdout: backlog ? text : `${prev.stdout}${text}` }
          }
          if (stream === 'stderr') {
            return { ...prev, stderr: backlog ? text : `${prev.stderr}${text}` }
          }
          if (stream === 'transcript') {
            return {
              ...prev,
              transcript: backlog
                ? appendTranscriptText(createTranscriptParseState(), text)
                : appendTranscriptText(prev.transcript, text),
            }
          }
          return prev
        })
      },
      onError: (err) => {
        if (!cancelled) {
          setError(err.message)
          setStatus('error')
        }
      },
    })

    return () => {
      cancelled = true
      sub.close()
    }
  }, [active, runId])

  return { buffers, status, error }
}
