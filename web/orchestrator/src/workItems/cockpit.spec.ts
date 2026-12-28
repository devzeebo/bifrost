import { describe, expect } from 'vitest'
import test from 'vitest-gwt'
import { bucketCockpit, formatElapsed, type CockpitSections } from './cockpit'
import type { WorkItemSummary, WorkItemWaitingGate } from './types'

describe('operator cockpit sections', () => {
  test('gated and held items need the operator, not under way', {
    given: {
      a_gated_item_a_held_item_and_a_running_item,
    },
    when: {
      the_board_is_bucketed,
    },
    then: {
      needs_you_holds_the_gated_and_held_items_longest_waiting_first,
      under_way_holds_only_the_running_item,
    },
  })

  test('failed items sort most recent first and finished hides hidden items', {
    given: {
      two_failures_and_two_successes_one_hidden,
    },
    when: {
      the_board_is_bucketed,
    },
    then: {
      failed_is_most_recent_first,
      finished_omits_the_hidden_item,
    },
  })

  test('not started sorts oldest first', {
    given: {
      two_pending_items,
    },
    when: {
      the_board_is_bucketed,
    },
    then: {
      not_started_is_oldest_first,
    },
  })

  test('elapsed time is compact', {
    given: {},
    when: {},
    then: {
      elapsed_times_use_the_largest_unit,
    },
  })
})

type Context = {
  pending: WorkItemSummary[]
  active: WorkItemSummary[]
  terminal: WorkItemSummary[]
  hidden: Set<string>
  sections: CockpitSections
}

function a_gated_item_a_held_item_and_a_running_item(this: Context) {
  this.pending = []
  this.terminal = []
  this.hidden = new Set()
  this.active = [
    summary('running', 'executing', '2026-12-22T10:00:00Z'),
    summary('gated', 'executing', '2026-12-22T09:00:00Z', [gate('2026-12-22T11:00:00Z')]),
    summary('held', 'needs-attention', '2026-12-22T10:30:00Z'),
  ]
}

function two_failures_and_two_successes_one_hidden(this: Context) {
  this.pending = []
  this.active = []
  this.hidden = new Set(['done-hidden'])
  this.terminal = [
    summary('failed-old', 'failed', '2026-12-22T08:00:00Z'),
    summary('failed-new', 'failed', '2026-12-22T09:00:00Z'),
    summary('done', 'succeeded', '2026-12-22T09:00:00Z'),
    summary('done-hidden', 'succeeded', '2026-12-22T09:00:00Z'),
  ]
}

function two_pending_items(this: Context) {
  this.active = []
  this.terminal = []
  this.hidden = new Set()
  this.pending = [
    summary('newer', 'pending', '2026-12-22T09:00:00Z'),
    summary('older', 'pending', '2026-12-22T08:00:00Z'),
  ]
}

function the_board_is_bucketed(this: Context) {
  this.sections = bucketCockpit(this.pending, this.active, this.terminal, this.hidden)
}

function needs_you_holds_the_gated_and_held_items_longest_waiting_first(this: Context) {
  expect(this.sections.needsYou.map((item) => item.id)).toEqual(['held', 'gated'])
}

function under_way_holds_only_the_running_item(this: Context) {
  expect(this.sections.underWay.map((item) => item.id)).toEqual(['running'])
}

function failed_is_most_recent_first(this: Context) {
  expect(this.sections.failed.map((item) => item.id)).toEqual(['failed-new', 'failed-old'])
}

function finished_omits_the_hidden_item(this: Context) {
  expect(this.sections.finished.map((item) => item.id)).toEqual(['done'])
}

function not_started_is_oldest_first(this: Context) {
  expect(this.sections.notStarted.map((item) => item.id)).toEqual(['older', 'newer'])
}

function elapsed_times_use_the_largest_unit() {
  const now = Date.parse('2026-12-22T12:00:00Z')
  expect(formatElapsed('2026-12-22T11:59:50Z', now)).toBe('10s')
  expect(formatElapsed('2026-12-22T11:48:00Z', now)).toBe('12m')
  expect(formatElapsed('2026-12-22T09:00:00Z', now)).toBe('3h')
  expect(formatElapsed('2026-12-20T12:00:00Z', now)).toBe('2d')
  expect(formatElapsed(null, now)).toBeNull()
}

const summary = (
  id: string,
  status: WorkItemSummary['status'],
  statusChangedAt: string,
  waitingGates: readonly WorkItemWaitingGate[] = [],
): WorkItemSummary => ({
  id,
  status,
  holderId: null,
  title: null,
  subtitle: null,
  statusChangedAt,
  currentStep: null,
  waitingGates,
})

const gate = (stoppedAt: string): WorkItemWaitingGate => ({
  workItemId: 'gated',
  workItemTitle: null,
  gateNodeId: 'gate-node',
  gateName: 'Gate',
  stoppedAt,
})
