export type TranscriptToolCall = {
  readonly kind: 'tool_call'
  readonly id: string
  readonly name: string
  readonly argumentsText: string
  readonly resultText: string | null
  readonly errored: boolean
}

export type TranscriptReasoning = {
  readonly kind: 'reasoning'
  readonly text: string
}

export type TranscriptMessage = {
  readonly kind: 'message'
  readonly role: string
  readonly text: string
}

export type TranscriptTurnItem = TranscriptToolCall | TranscriptReasoning | TranscriptMessage

export type TranscriptTurn = {
  readonly index: number
  readonly items: readonly TranscriptTurnItem[]
  readonly inputTokens: number | null
  readonly outputTokens: number | null
}

export type TranscriptParseState = {
  readonly turns: readonly TranscriptTurn[]
  readonly pendingLine: string
}

const emptyState = (): TranscriptParseState => ({ turns: [], pendingLine: '' })

export const createTranscriptParseState = (): TranscriptParseState => emptyState()

/** Append streamed transcript text (may be partial lines) and return updated turns. */
export const appendTranscriptText = (
  state: TranscriptParseState,
  chunk: string,
): TranscriptParseState => {
  const combined = `${state.pendingLine}${chunk}`
  const parts = combined.split('\n')
  const pendingLine = parts.pop() ?? ''
  const next = [...state.turns]
  for (const raw of parts) {
    const trimmed = raw.trim()
    if (trimmed.length === 0) {
      continue
    }
    applyJsonlLine(next, trimmed)
  }
  return { turns: next, pendingLine }
}

/** Parse a complete transcript string (historical `/get-run` blob). */
export const parseTranscriptTurns = (text: string): readonly TranscriptTurn[] => {
  const state = appendTranscriptText(emptyState(), text.endsWith('\n') ? text : `${text}\n`)
  return state.turns
}

const applyJsonlLine = (turns: TranscriptTurn[], line: string): void => {
  let parsed: unknown
  try {
    parsed = JSON.parse(line) as unknown
  } catch {
    pushItem(turns, { kind: 'message', role: 'event', text: line })
    return
  }
  if (typeof parsed !== 'object' || parsed === null || Array.isArray(parsed)) {
    pushItem(turns, { kind: 'message', role: 'event', text: line })
    return
  }
  const record = parsed as Record<string, unknown>
  const type = typeof record['type'] === 'string' ? record['type'] : null
  const role = typeof record['role'] === 'string' ? record['role'] : null

  if (type === 'function_call') {
    const callId =
      typeof record['call_id'] === 'string'
        ? record['call_id']
        : typeof record['id'] === 'string'
          ? record['id']
          : `call-${turns.length}`
    const name = typeof record['name'] === 'string' ? record['name'] : 'tool'
    const args =
      typeof record['arguments'] === 'string'
        ? record['arguments']
        : JSON.stringify(record['arguments'] ?? {}, null, 2)
    pushItem(turns, {
      kind: 'tool_call',
      id: callId,
      name,
      argumentsText: args,
      resultText: null,
      errored: false,
    })
    attachUsage(turns, record)
    return
  }

  if (type === 'function_call_output') {
    const callId = typeof record['call_id'] === 'string' ? record['call_id'] : null
    const output =
      typeof record['output'] === 'string'
        ? record['output']
        : JSON.stringify(record['output'] ?? record, null, 2)
    if (callId !== null) {
      attachToolResult(turns, callId, output)
    } else {
      pushItem(turns, { kind: 'message', role: 'tool', text: output })
    }
    return
  }

  if (type === 'reasoning' || looksLikeReasoning(record)) {
    pushItem(turns, { kind: 'reasoning', text: extractText(record) })
    attachUsage(turns, record)
    return
  }

  if (role === 'user') {
    // Start a new turn on each user message after the first contentful turn.
    if (turns.length === 0 || turnHasContent(turns[turns.length - 1]!)) {
      turns.push({
        index: turns.length + 1,
        items: [],
        inputTokens: null,
        outputTokens: null,
      })
    }
    pushItem(turns, { kind: 'message', role: 'user', text: extractText(record) })
    attachUsage(turns, record)
    return
  }

  if (role === 'assistant' || type === 'message') {
    pushItem(turns, {
      kind: 'message',
      role: role ?? 'assistant',
      text: extractText(record),
    })
    attachUsage(turns, record)
    return
  }

  pushItem(turns, {
    kind: 'message',
    role: type ?? role ?? 'event',
    text: extractText(record),
  })
  attachUsage(turns, record)
}

const pushItem = (turns: TranscriptTurn[], item: TranscriptTurnItem): void => {
  if (turns.length === 0) {
    turns.push({
      index: 1,
      items: [item],
      inputTokens: null,
      outputTokens: null,
    })
    return
  }
  const last = turns[turns.length - 1]!
  turns[turns.length - 1] = { ...last, items: [...last.items, item] }
}

const attachToolResult = (turns: TranscriptTurn[], callId: string, output: string): void => {
  for (let t = turns.length - 1; t >= 0; t -= 1) {
    const turn = turns[t]!
    const items = turn.items.map((item) => {
      if (item.kind === 'tool_call' && item.id === callId && item.resultText === null) {
        return {
          ...item,
          resultText: output,
          errored: looksLikeError(output),
        }
      }
      return item
    })
    if (items.some((item, i) => item !== turn.items[i])) {
      turns[t] = { ...turn, items }
      return
    }
  }
  pushItem(turns, { kind: 'message', role: 'tool', text: output })
}

const attachUsage = (turns: TranscriptTurn[], record: Record<string, unknown>): void => {
  const usage = record['usage']
  if (typeof usage !== 'object' || usage === null || Array.isArray(usage) || turns.length === 0) {
    return
  }
  const u = usage as Record<string, unknown>
  const input =
    typeof u['inputTokens'] === 'number'
      ? u['inputTokens']
      : typeof u['input_tokens'] === 'number'
        ? u['input_tokens']
        : null
  const output =
    typeof u['outputTokens'] === 'number'
      ? u['outputTokens']
      : typeof u['output_tokens'] === 'number'
        ? u['output_tokens']
        : null
  if (input === null && output === null) {
    return
  }
  const last = turns[turns.length - 1]!
  turns[turns.length - 1] = {
    ...last,
    inputTokens: input ?? last.inputTokens,
    outputTokens: output ?? last.outputTokens,
  }
}

const extractText = (record: Record<string, unknown>): string => {
  const content = record['content'] ?? record['text'] ?? record['message']
  if (typeof content === 'string') {
    return content
  }
  if (Array.isArray(content)) {
    const parts: string[] = []
    for (const part of content) {
      if (typeof part === 'string') {
        parts.push(part)
        continue
      }
      if (typeof part === 'object' && part !== null && !Array.isArray(part)) {
        const p = part as Record<string, unknown>
        if (typeof p['text'] === 'string') {
          parts.push(p['text'])
        } else if (typeof p['reasoning_text'] === 'string') {
          parts.push(p['reasoning_text'])
        } else if (p['type'] === 'output_text' && typeof p['text'] === 'string') {
          parts.push(p['text'])
        }
      }
    }
    if (parts.length > 0) {
      return parts.join('\n')
    }
  }
  if (
    Array.isArray(record['content']) === false &&
    typeof record['summary'] === 'object' &&
    record['summary'] !== null
  ) {
    // reasoning summaries sometimes nest text
  }
  return JSON.stringify(record, null, 2)
}

const looksLikeReasoning = (record: Record<string, unknown>): boolean => {
  if (record['type'] === 'reasoning') {
    return true
  }
  const content = record['content']
  if (!Array.isArray(content)) {
    return false
  }
  return content.some(
    (part) =>
      typeof part === 'object' &&
      part !== null &&
      !Array.isArray(part) &&
      (part as Record<string, unknown>)['type'] === 'reasoning_text',
  )
}

const turnHasContent = (turn: TranscriptTurn): boolean => turn.items.length > 0

/**
 * Tool results often embed source that mentions "error"/"failed". Only treat
 * harness/tool failure envelopes as errors — not successful code dumps.
 */
export const looksLikeError = (text: string): boolean => {
  const trimmed = text.trimStart()
  if (/^error\s*:/i.test(trimmed)) {
    return true
  }
  if (/^codegraph\s+(init|index|explore)\s+failed\b/i.test(trimmed)) {
    return true
  }
  if (/^codegraph\s+index\s+not\s+ready\b/i.test(trimmed)) {
    return true
  }
  return false
}

export const summarizeToolArgs = (argumentsText: string, max = 72): string => {
  const trimmed = argumentsText.trim()
  if (trimmed.length <= max) {
    return trimmed
  }
  try {
    const parsed = JSON.parse(trimmed) as unknown
    if (typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)) {
      const entries = Object.entries(parsed as Record<string, unknown>).slice(0, 3)
      const compact = entries
        .map(([key, value]) => {
          const v =
            typeof value === 'string'
              ? value
              : value === null || value === undefined
                ? String(value)
                : JSON.stringify(value)
          return `${key}=${v}`
        })
        .join(' ')
      return compact.length <= max ? compact : `${compact.slice(0, max - 1)}…`
    }
  } catch {
    // fall through
  }
  return `${trimmed.slice(0, max - 1)}…`
}
