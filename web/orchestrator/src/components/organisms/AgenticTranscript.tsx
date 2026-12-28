import { useState } from 'react'
import {
  parseTranscriptTurns,
  summarizeToolArgs,
  type TranscriptTurn,
  type TranscriptTurnItem,
} from '../../workItems/parseTranscriptTurns'

type AgenticTranscriptProps = {
  readonly text?: string
  readonly turns?: readonly TranscriptTurn[]
  readonly truncated?: boolean
}

export const AgenticTranscript = ({
  text,
  turns: turnsProp,
  truncated = false,
}: AgenticTranscriptProps) => {
  const turns = turnsProp ?? (typeof text === 'string' ? parseTranscriptTurns(text) : [])
  if (turns.length === 0) {
    return <p className="text-sm text-muted">No transcript yet.</p>
  }
  return (
    <div className="flex flex-col gap-3">
      {truncated ? (
        <p className="text-xs text-muted">Transcript truncated for display.</p>
      ) : null}
      {turns.map((turn) => (
        <TurnCard key={turn.index} turn={turn} />
      ))}
    </div>
  )
}

const TurnCard = ({ turn }: { readonly turn: TranscriptTurn }) => {
  const usage =
    turn.inputTokens !== null || turn.outputTokens !== null
      ? `in ${turn.inputTokens ?? '—'} · out ${turn.outputTokens ?? '—'}`
      : null
  return (
    <div className="border border-line bg-ink/40 px-3 py-3">
      <div className="mb-2 flex flex-wrap items-center justify-between gap-2">
        <span className="text-xs tracking-[0.14em] text-muted uppercase">
          Turn {turn.index}
        </span>
        {usage !== null ? <span className="font-mono text-[10px] text-muted">{usage}</span> : null}
      </div>
      <div className="flex flex-col gap-2">
        {turn.items.map((item, index) => (
          <TurnItemView key={`${turn.index}-${index}-${item.kind}`} item={item} />
        ))}
      </div>
    </div>
  )
}

const TurnItemView = ({ item }: { readonly item: TranscriptTurnItem }) => {
  if (item.kind === 'reasoning') {
    return <ReasoningBlock text={item.text} />
  }
  if (item.kind === 'tool_call') {
    return <ToolChip item={item} />
  }
  return (
    <div className="border border-line/80 px-3 py-2">
      <p className="text-[10px] tracking-[0.14em] text-muted uppercase">{item.role}</p>
      <p className="mt-1 whitespace-pre-wrap text-sm text-fg">{item.text}</p>
    </div>
  )
}

const ReasoningBlock = ({ text }: { readonly text: string }) => {
  const long = text.length > 280
  const [open, setOpen] = useState(!long)
  return (
    <div className="border border-dashed border-line px-3 py-2">
      <button
        type="button"
        className="flex w-full items-center justify-between gap-2 text-left text-[10px] tracking-[0.14em] text-muted uppercase"
        onClick={() => {
          setOpen((value) => !value)
        }}
      >
        <span>thinking</span>
        <span>{open ? 'hide' : 'show'}</span>
      </button>
      {open ? (
        <p className="mt-2 whitespace-pre-wrap text-xs text-muted">{text}</p>
      ) : (
        <p className="mt-2 text-xs text-muted">{text.slice(0, 160)}…</p>
      )}
    </div>
  )
}

const ToolChip = ({
  item,
}: {
  readonly item: Extract<TranscriptTurnItem, { kind: 'tool_call' }>
}) => {
  const [open, setOpen] = useState(false)
  const summary = summarizeToolArgs(item.argumentsText)
  const tone = item.errored
    ? 'border-signal text-signal'
    : item.resultText === null
      ? 'border-signal-dim text-signal-dim'
      : 'border-line text-fg'
  return (
    <div className={`border px-3 py-2 ${tone}`}>
      <button
        type="button"
        className="flex w-full flex-wrap items-center gap-2 text-left"
        onClick={() => {
          setOpen((value) => !value)
        }}
      >
        <span className="rounded-sm border border-current px-2 py-0.5 font-mono text-[11px]">
          {item.name}
        </span>
        <span className="min-w-0 flex-1 truncate font-mono text-[11px] text-muted">{summary}</span>
        <span className="text-[10px] tracking-[0.12em] text-muted uppercase">
          {item.resultText === null ? 'pending' : item.errored ? 'error' : 'ok'}
        </span>
      </button>
      {open ? (
        <div className="mt-2 flex flex-col gap-2">
          <pre className="whitespace-pre-wrap [overflow-wrap:anywhere] font-mono text-[11px] text-muted">
            {item.argumentsText}
          </pre>
          {item.resultText !== null ? (
            <pre className="whitespace-pre-wrap [overflow-wrap:anywhere] font-mono text-[11px] text-fg">
              {item.resultText}
            </pre>
          ) : null}
        </div>
      ) : null}
    </div>
  )
}
