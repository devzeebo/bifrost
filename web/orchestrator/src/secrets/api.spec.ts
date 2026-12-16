import { describe, expect } from 'vitest'
import test from 'vitest-gwt'
import { parseSecretDetail, parseSecretList, secretScopeLabel } from './api'
import { sealSecret } from './envelope'

describe('secrets api parsers', () => {
  test('parses a global secret list without values', {
    given: {
      a_secret_list_payload,
    },
    when: {
      the_secret_list_is_parsed,
    },
    then: {
      the_secrets_are_returned_without_values,
      global_scope_is_labeled,
    },
  })

  test('labels a project secret as an override', {
    given: {
      a_project_secret_payload,
    },
    when: {
      the_secret_detail_is_parsed,
    },
    then: {
      project_override_is_labeled,
    },
  })

  test('rejects a malformed secret list', {
    given: {
      a_malformed_secret_list_payload,
    },
    when: {
      the_secret_list_is_parsed_expecting_failure,
    },
    then: {
      parsing_failed,
    },
  })

  test('seals a secret without putting the plaintext on the envelope', {
    given: {
      a_recipient_public_key,
    },
    when: {
      the_secret_is_sealed,
    },
    then: {
      the_envelope_omits_the_plaintext,
    },
  })
})

type Context = {
  payload: unknown
  secrets: ReturnType<typeof parseSecretList>
  secret: ReturnType<typeof parseSecretDetail>
  error: unknown
  publicKey: string
  keyId: string
  envelopeJson: string
}

function a_secret_list_payload(this: Context) {
  this.payload = {
    items: [
      {
        id: 's1',
        name: 'github-token',
        projectId: null,
        createdAt: '2026-01-01T00:00:00Z',
        updatedAt: '2026-01-01T00:00:00Z',
        value: 'should-not-be-parsed',
      },
    ],
  }
}

function a_project_secret_payload(this: Context) {
  this.payload = {
    id: 's2',
    name: 'github-token',
    projectId: 'p1',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-02T00:00:00Z',
  }
}

function a_malformed_secret_list_payload(this: Context) {
  this.payload = { items: [{ id: 5 }] }
}

function the_secret_list_is_parsed(this: Context) {
  this.secrets = parseSecretList(this.payload)
}

function the_secret_detail_is_parsed(this: Context) {
  this.secret = parseSecretDetail(this.payload)
}

function the_secret_list_is_parsed_expecting_failure(this: Context) {
  try {
    parseSecretList(this.payload)
  } catch (error) {
    this.error = error
  }
}

function the_secrets_are_returned_without_values(this: Context) {
  expect(this.secrets).toEqual([
    {
      id: 's1',
      name: 'github-token',
      projectId: null,
      createdAt: '2026-01-01T00:00:00Z',
      updatedAt: '2026-01-01T00:00:00Z',
    },
  ])
  expect(JSON.stringify(this.secrets)).not.toContain('should-not-be-parsed')
}

function global_scope_is_labeled(this: Context) {
  expect(secretScopeLabel(this.secrets[0]!)).toBe('Global')
}

function project_override_is_labeled(this: Context) {
  expect(this.secret.projectId).toBe('p1')
  expect(secretScopeLabel(this.secret)).toBe('Project override')
}

function parsing_failed(this: Context) {
  expect(this.error).toBeInstanceOf(Error)
}

async function a_recipient_public_key(this: Context) {
  const pair = await crypto.subtle.generateKey(
    {
      name: 'RSA-OAEP',
      modulusLength: 2048,
      publicExponent: new Uint8Array([1, 0, 1]),
      hash: 'SHA-256',
    },
    true,
    ['encrypt', 'decrypt'],
  )
  const spki = new Uint8Array(await crypto.subtle.exportKey('spki', pair.publicKey))
  this.publicKey = bytesToBase64(spki)
  const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', spki))
  this.keyId = bytesToBase64(digest)
}

async function the_secret_is_sealed(this: Context) {
  const envelope = await sealSecret(
    this.publicKey,
    this.keyId,
    'ghp_secret_value',
    'create:11111111-1111-1111-1111-111111111111',
  )
  this.envelopeJson = JSON.stringify(envelope)
}

function the_envelope_omits_the_plaintext(this: Context) {
  expect(this.envelopeJson).not.toContain('ghp_secret_value')
  expect(this.envelopeJson).toContain(this.keyId)
}

function bytesToBase64(bytes: Uint8Array): string {
  let binary = ''
  for (const byte of bytes) {
    binary += String.fromCharCode(byte)
  }
  return btoa(binary)
}
