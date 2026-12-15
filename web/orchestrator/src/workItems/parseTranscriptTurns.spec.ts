import { describe, expect } from 'vitest'
import test from 'vitest-gwt'
import {
  appendTranscriptText,
  createTranscriptParseState,
  looksLikeError,
  parseTranscriptTurns,
  summarizeToolArgs,
  type TranscriptParseState,
  type TranscriptTurn,
} from './parseTranscriptTurns'

describe('parseTranscriptTurns', () => {
  test('groups user and assistant messages into turns', {
    given: {
      a_two_turn_transcript,
    },
    when: {
      the_transcript_is_parsed,
    },
    then: {
      there_are_two_turns,
      the_first_turn_has_user_then_assistant,
      the_second_turn_starts_with_user,
    },
  })

  test('attaches tool results to matching call ids', {
    given: {
      a_transcript_with_a_tool_call_and_result,
    },
    when: {
      the_transcript_is_parsed,
    },
    then: {
      the_tool_call_has_its_result,
      the_tool_call_is_not_errored,
    },
  })

  test('marks tool results that look like errors', {
    given: {
      a_transcript_with_a_failed_tool_result,
    },
    when: {
      the_transcript_is_parsed,
    },
    then: {
      the_tool_call_is_errored,
    },
  })

  test('buffers incomplete trailing lines until a newline arrives', {
    given: {
      an_empty_parse_state,
      a_partial_jsonl_chunk,
    },
    when: {
      the_partial_chunk_is_appended,
    },
    then: {
      no_turns_are_ready_yet,
      pending_line_holds_the_partial,
    },
  })

  test('completes a buffered line on the next chunk', {
    given: {
      an_empty_parse_state,
      a_partial_jsonl_chunk,
    },
    when: {
      the_partial_chunk_is_appended,
      the_rest_of_the_line_is_appended,
    },
    then: {
      one_turn_with_a_user_message_is_ready,
      pending_line_is_empty,
    },
  })

  test('collapses reasoning blocks from type reasoning', {
    given: {
      a_transcript_with_reasoning,
    },
    when: {
      the_transcript_is_parsed,
    },
    then: {
      the_turn_includes_a_reasoning_item,
    },
  })
})

describe('summarizeToolArgs', () => {
  test('compacts object arguments', {
    given: {
      long_object_arguments,
    },
    when: {
      arguments_are_summarized,
    },
    then: {
      the_summary_is_compact_key_values,
    },
  })
})

describe('looksLikeError', () => {
  test('detects harness Error envelopes', {
    given: {
      an_errorish_tool_output,
    },
    when: {
      error_detection_runs,
    },
    then: {
      the_output_looks_like_an_error,
    },
  })

  test('does not flag successful code dumps that mention error types', {
    given: {
      a_successful_codegraph_dump_mentioning_error,
    },
    when: {
      error_detection_runs,
    },
    then: {
      the_output_does_not_look_like_an_error,
    },
  })
})

type Context = {
  text: string
  turns: readonly TranscriptTurn[]
  state: TranscriptParseState
  partialChunk: string
  restChunk: string
  argumentsText: string
  summary: string
  errorText: string
  isError: boolean
}

function a_two_turn_transcript(this: Context) {
  this.text = [
    JSON.stringify({ role: 'user', content: 'first ask' }),
    JSON.stringify({ role: 'assistant', content: 'first reply' }),
    JSON.stringify({ role: 'user', content: 'second ask' }),
    JSON.stringify({ role: 'assistant', content: 'second reply' }),
  ].join('\n')
}

function a_transcript_with_a_tool_call_and_result(this: Context) {
  this.text = [
    JSON.stringify({ role: 'user', content: 'use the tool' }),
    JSON.stringify({
      type: 'function_call',
      call_id: 'call-1',
      name: 'read_file',
      arguments: '{"path":"a.ts"}',
    }),
    JSON.stringify({
      type: 'function_call_output',
      call_id: 'call-1',
      output: 'export const x = 1',
    }),
  ].join('\n')
}

function a_transcript_with_a_failed_tool_result(this: Context) {
  this.text = [
    JSON.stringify({
      type: 'function_call',
      call_id: 'call-err',
      name: 'shell',
      arguments: '{"cmd":"boom"}',
    }),
    JSON.stringify({
      type: 'function_call_output',
      call_id: 'call-err',
      output: 'Error: Command failed: timed out',
    }),
  ].join('\n')
}

function a_transcript_with_reasoning(this: Context) {
  this.text = [
    JSON.stringify({ role: 'user', content: 'think' }),
    JSON.stringify({ type: 'reasoning', content: 'considering options' }),
    JSON.stringify({ role: 'assistant', content: 'done' }),
  ].join('\n')
}

function an_empty_parse_state(this: Context) {
  this.state = createTranscriptParseState()
}

function a_partial_jsonl_chunk(this: Context) {
  this.partialChunk = '{"role":"user","content":"hel'
  this.restChunk = 'lo"}\n'
}

function long_object_arguments(this: Context) {
  this.argumentsText = JSON.stringify({
    path: '/very/long/path/to/a/file/that/should/be/truncated.ts',
    mode: 'read',
    extra: true,
  })
}

function an_errorish_tool_output(this: Context) {
  this.errorText = 'Error: not ready'
}

function a_successful_codegraph_dump_mentioning_error(this: Context) {
  this.errorText = [
    '**Exploration: work item API dismiss failed status**',
    '',
    'fetchTerminalWorkItems → TrackedWorkItemError',
    '',
    '> **Exploration guidance — advisory only**',
  ].join('\n')
}

function the_transcript_is_parsed(this: Context) {
  this.turns = parseTranscriptTurns(this.text)
}

function the_partial_chunk_is_appended(this: Context) {
  this.state = appendTranscriptText(this.state, this.partialChunk)
}

function the_rest_of_the_line_is_appended(this: Context) {
  this.state = appendTranscriptText(this.state, this.restChunk)
}

function arguments_are_summarized(this: Context) {
  this.summary = summarizeToolArgs(this.argumentsText, 48)
}

function error_detection_runs(this: Context) {
  this.isError = looksLikeError(this.errorText)
}

function there_are_two_turns(this: Context) {
  expect(this.turns).toHaveLength(2)
}

function the_first_turn_has_user_then_assistant(this: Context) {
  const items = this.turns[0]!.items
  expect(items[0]).toMatchObject({ kind: 'message', role: 'user', text: 'first ask' })
  expect(items[1]).toMatchObject({ kind: 'message', role: 'assistant', text: 'first reply' })
}

function the_second_turn_starts_with_user(this: Context) {
  expect(this.turns[1]!.items[0]).toMatchObject({
    kind: 'message',
    role: 'user',
    text: 'second ask',
  })
}

function the_tool_call_has_its_result(this: Context) {
  const tool = this.turns[0]!.items.find((item) => item.kind === 'tool_call')
  expect(tool).toMatchObject({
    kind: 'tool_call',
    id: 'call-1',
    name: 'read_file',
    resultText: 'export const x = 1',
  })
}

function the_tool_call_is_not_errored(this: Context) {
  const tool = this.turns[0]!.items.find((item) => item.kind === 'tool_call')
  expect(tool).toMatchObject({ errored: false })
}

function the_tool_call_is_errored(this: Context) {
  const tool = this.turns[0]!.items.find((item) => item.kind === 'tool_call')
  expect(tool).toMatchObject({ errored: true })
}

function no_turns_are_ready_yet(this: Context) {
  expect(this.state.turns).toHaveLength(0)
}

function pending_line_holds_the_partial(this: Context) {
  expect(this.state.pendingLine).toBe(this.partialChunk)
}

function one_turn_with_a_user_message_is_ready(this: Context) {
  expect(this.state.turns).toHaveLength(1)
  expect(this.state.turns[0]!.items[0]).toMatchObject({
    kind: 'message',
    role: 'user',
    text: 'hello',
  })
}

function pending_line_is_empty(this: Context) {
  expect(this.state.pendingLine).toBe('')
}

function the_turn_includes_a_reasoning_item(this: Context) {
  expect(this.turns[0]!.items.some((item) => item.kind === 'reasoning')).toBe(true)
}

function the_summary_is_compact_key_values(this: Context) {
  expect(this.summary.length).toBeLessThanOrEqual(48)
  expect(this.summary).toContain('path=')
  expect(this.summary).toContain('…')
}

function the_output_looks_like_an_error(this: Context) {
  expect(this.isError).toBe(true)
}

function the_output_does_not_look_like_an_error(this: Context) {
  expect(this.isError).toBe(false)
}
