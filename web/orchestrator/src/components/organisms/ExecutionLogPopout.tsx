import { useEffect, useMemo, useRef, useState, type PointerEvent as ReactPointerEvent } from 'react'
import {
  appendTranscriptText,
  createTranscriptParseState,
  type TranscriptParseState,
} from '../../workItems/parseTranscriptTurns'
import { fetchRun } from '../../workItems/runs'
import { subscribeRunExecutionLog } from '../../workItems/subscribeRunExecutionLog'
import { AgenticTranscript } from './AgenticTranscript'

export type ExecutionLogPopoutModel = {
  readonly key: string
  readonly runId: string
  readonly workItemId: string
  readonly nodeName: string
  readonly style: 'harness' | 'script' | 'unknown'
  readonly active: boolean
  readonly x: number
  readonly y: number
}

type ExecutionLogPopoutProps = {
  readonly model: ExecutionLogPopoutModel
  readonly onClose: (key: string) => void
  readonly onMove: (key: string, x: number, y: number) => void
}

type StreamBuffers = {
  stdout: string
  stderr: string
  transcript: TranscriptParseState
}

export const ExecutionLogPopout = ({ model, onClose, onMove }: ExecutionLogPopoutProps) => {
  const [buffers, setBuffers] = useState<StreamBuffers>(() => ({
    stdout: '',
    stderr: '',
    transcript: createTranscriptParseState(),
  }))
  const [status, setStatus] = useState<'connecting' | 'live' | 'ended' | 'error'>('connecting')
  const [error, setError] = useState<string | null>(null)
  const dragRef = useRef<{
    pointerId: number
    startX: number
    startY: number
    originX: number
    originY: number
  } | null>(null)

  useEffect(() => {
    let cancelled = false
    setBuffers({
      stdout: '',
      stderr: '',
      transcript: createTranscriptParseState(),
    })
    setStatus('connecting')
    setError(null)

    if (!model.active) {
      void fetchRun(model.runId)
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

    const sub = subscribeRunExecutionLog(model.runId, {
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
            return {
              ...prev,
              stdout: backlog ? text : `${prev.stdout}${text}`,
            }
          }
          if (stream === 'stderr') {
            return {
              ...prev,
              stderr: backlog ? text : `${prev.stderr}${text}`,
            }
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
  }, [model.active, model.runId])

  const onHeaderPointerDown = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (event.button !== 0) {
      return
    }
    event.currentTarget.setPointerCapture(event.pointerId)
    dragRef.current = {
      pointerId: event.pointerId,
      startX: event.clientX,
      startY: event.clientY,
      originX: model.x,
      originY: model.y,
    }
  }

  const onHeaderPointerMove = (event: ReactPointerEvent<HTMLDivElement>) => {
    const drag = dragRef.current
    if (drag === null || drag.pointerId !== event.pointerId) {
      return
    }
    onMove(
      model.key,
      drag.originX + (event.clientX - drag.startX),
      drag.originY + (event.clientY - drag.startY),
    )
  }

  const onHeaderPointerUp = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (dragRef.current?.pointerId === event.pointerId) {
      dragRef.current = null
      if (event.currentTarget.hasPointerCapture(event.pointerId)) {
        event.currentTarget.releasePointerCapture(event.pointerId)
      }
    }
  }

  const harnessFocused = model.style !== 'script'
  const statusLabel = useMemo(() => {
    switch (status) {
      case 'connecting':
        return 'connecting'
      case 'live':
        return 'live'
      case 'ended':
        return 'ended'
      case 'error':
        return 'error'
    }
  }, [status])

  return (
    <div
      className="pointer-events-auto absolute z-20 flex w-[28rem] max-w-[calc(100%-1.5rem)] flex-col border border-line bg-surface shadow-lg"
      style={{ left: model.x, top: model.y, maxHeight: '24rem' }}
    >
      <div
        className="flex cursor-grab items-center justify-between gap-2 border-b border-line px-3 py-2 active:cursor-grabbing"
        onPointerDown={onHeaderPointerDown}
        onPointerMove={onHeaderPointerMove}
        onPointerUp={onHeaderPointerUp}
        onPointerCancel={onHeaderPointerUp}
      >
        <div className="min-w-0 flex flex-col">
          <span className="truncate text-sm text-fg">{model.nodeName}</span>
          <span className="text-[10px] tracking-[0.14em] text-muted uppercase">
            {model.style} · {statusLabel}
          </span>
        </div>
        <button
          type="button"
          className="shrink-0 px-2 py-1 text-xs text-muted hover:text-fg"
          onClick={() => {
            onClose(model.key)
          }}
        >
          close
        </button>
      </div>
      <div className="min-h-0 flex-1 overflow-y-auto px-3 py-3">
        {error !== null ? <p className="mb-2 text-xs text-signal">{error}</p> : null}
        {harnessFocused ? (
          <div className="flex flex-col gap-3">
            <AgenticTranscript turns={buffers.transcript.turns} />
            {(buffers.stdout.length > 0 || buffers.stderr.length > 0) && (
              <details className="border border-line px-3 py-2">
                <summary className="cursor-pointer text-[10px] tracking-[0.14em] text-muted uppercase">
                  process stdout / stderr
                </summary>
                {buffers.stdout.length > 0 ? (
                  <pre className="mt-2 overflow-x-auto whitespace-pre-wrap font-mono text-[11px] text-fg">
                    {buffers.stdout}
                  </pre>
                ) : null}
                {buffers.stderr.length > 0 ? (
                  <pre className="mt-2 overflow-x-auto whitespace-pre-wrap font-mono text-[11px] text-signal">
                    {buffers.stderr}
                  </pre>
                ) : null}
              </details>
            )}
          </div>
        ) : (
          <div className="flex flex-col gap-2">
            <pre className="overflow-x-auto whitespace-pre-wrap font-mono text-[11px] text-fg">
              {buffers.stdout || '…'}
            </pre>
            {buffers.stderr.length > 0 ? (
              <pre className="overflow-x-auto whitespace-pre-wrap font-mono text-[11px] text-signal">
                {buffers.stderr}
              </pre>
            ) : null}
          </div>
        )}
      </div>
    </div>
  )
}
