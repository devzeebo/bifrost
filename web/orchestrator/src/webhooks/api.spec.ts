import { describe, expect } from 'vitest'
import test from 'vitest-gwt'
import { omitPayloadField, parseWebhookRule, parseWebhookRuleList, ruleFilterLabel } from './api'

describe('webhook rule api parsers', () => {
  test('parses a webhook rule list', {
    given: {
      a_webhook_rule_list_payload,
    },
    when: {
      the_webhook_rule_list_is_parsed,
    },
    then: {
      the_rules_are_returned,
      a_repo_filter_is_labeled,
    },
  })

  test('omits the payload field from static data', {
    given: {
      static_data_with_a_payload_field,
    },
    when: {
      the_payload_field_is_omitted,
    },
    then: {
      the_other_inputs_remain,
    },
  })

  test('rejects a malformed webhook rule list', {
    given: {
      a_malformed_webhook_rule_list_payload,
    },
    when: {
      the_webhook_rule_list_is_parsed_expecting_failure,
    },
    then: {
      parsing_failed,
    },
  })
})

type Context = {
  payload: unknown
  rules: ReturnType<typeof parseWebhookRuleList>
  rule: ReturnType<typeof parseWebhookRule>
  error: unknown
  data: Record<string, unknown>
  omitted: Record<string, unknown>
}

function a_webhook_rule_list_payload(this: Context) {
  this.payload = {
    items: [
      {
        id: 'r1',
        event: 'push',
        owner: 'acme',
        repo: 'widgets',
        targetKind: 'workflow',
        workflowId: 'w1',
        data: { title: 'keep' },
        payloadField: 'payload',
        actions: ['opened'],
      },
    ],
  }
}

function a_malformed_webhook_rule_list_payload(this: Context) {
  this.payload = { items: [{ id: 5 }] }
}

function static_data_with_a_payload_field(this: Context) {
  this.data = { title: 'keep', payload: 'nope' }
}

function the_webhook_rule_list_is_parsed(this: Context) {
  this.rules = parseWebhookRuleList(this.payload)
  this.rule = this.rules[0]!
}

function the_webhook_rule_list_is_parsed_expecting_failure(this: Context) {
  try {
    parseWebhookRuleList(this.payload)
  } catch (error) {
    this.error = error
  }
}

function the_payload_field_is_omitted(this: Context) {
  this.omitted = omitPayloadField(this.data, 'payload')
}

function the_rules_are_returned(this: Context) {
  expect(this.rules).toEqual([
    {
      id: 'r1',
      event: 'push',
      owner: 'acme',
      repo: 'widgets',
      targetKind: 'workflow',
      workflowId: 'w1',
      data: { title: 'keep' },
      payloadField: 'payload',
      actions: ['opened'],
    },
  ])
}

function a_repo_filter_is_labeled(this: Context) {
  expect(ruleFilterLabel(this.rule)).toBe('acme/widgets')
}

function the_other_inputs_remain(this: Context) {
  expect(this.omitted).toEqual({ title: 'keep' })
}

function parsing_failed(this: Context) {
  expect(this.error).toBeInstanceOf(Error)
}
