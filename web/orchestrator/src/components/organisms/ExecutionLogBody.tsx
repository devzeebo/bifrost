import type { ExecutionLogBuffers } from '../../workItems/useRunExecutionLog'
import { AgenticTranscript } from './AgenticTranscript'

export type ExecutionLogStyle = 'harness' | 'script' | 'unknown'

type ExecutionLogBodyProps = {
  readonly style: ExecutionLogStyle
  readonly buffers: ExecutionLogBuffers
  readonly error: string | null
}

export const ExecutionLogBody = ({ style, buffers, error }: ExecutionLogBodyProps) => (
  <>
    {error !== null ? <p className="mb-2 text-xs text-signal">{error}</p> : null}
    {style !== 'script' ? (
      <div className="flex flex-col gap-3">
        <AgenticTranscript turns={buffers.transcript.turns} />
        {(buffers.stdout.length > 0 || buffers.stderr.length > 0) && (
          <details className="border-t border-line pt-2">
            <summary className="cursor-pointer text-[10px] tracking-[0.14em] text-muted uppercase">
              process stdout / stderr
            </summary>
            {buffers.stdout.length > 0 ? (
              <pre className="mt-2 whitespace-pre-wrap [overflow-wrap:anywhere] font-mono text-[11px] text-fg">
                {buffers.stdout}
              </pre>
            ) : null}
            {buffers.stderr.length > 0 ? (
              <pre className="mt-2 whitespace-pre-wrap [overflow-wrap:anywhere] font-mono text-[11px] text-signal">
                {buffers.stderr}
              </pre>
            ) : null}
          </details>
        )}
      </div>
    ) : (
      <div className="flex flex-col gap-2">
        <pre className="whitespace-pre-wrap [overflow-wrap:anywhere] font-mono text-[11px] text-fg">
          {buffers.stdout || '…'}
        </pre>
        {buffers.stderr.length > 0 ? (
          <pre className="whitespace-pre-wrap [overflow-wrap:anywhere] font-mono text-[11px] text-signal">
            {buffers.stderr}
          </pre>
        ) : null}
      </div>
    )}
  </>
)
