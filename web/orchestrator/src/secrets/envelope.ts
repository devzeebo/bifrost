export type SecretEnvelope = {
  readonly keyId: string
  readonly wrappedKey: string
  readonly nonce: string
  readonly ciphertext: string
  readonly tag: string
}

export type SecretsPublicKey = {
  readonly keyId: string
  readonly algorithm: string
  readonly publicKey: string
}

const rsaAlgorithm = {
  name: 'RSA-OAEP',
  modulusLength: 2048,
  publicExponent: new Uint8Array([1, 0, 1]),
  hash: 'SHA-256',
} as const

export const sealSecret = async (
  publicKey: string,
  keyId: string,
  value: string,
  associatedData: string,
): Promise<SecretEnvelope> => {
  const subtle = globalThis.crypto.subtle
  const recipient = await subtle.importKey(
    'spki',
    fromBase64(publicKey),
    rsaAlgorithm,
    false,
    ['encrypt'],
  )
  const aesKey = await subtle.generateKey({ name: 'AES-GCM', length: 256 }, true, ['encrypt'])
  const rawKey = new Uint8Array(await subtle.exportKey('raw', aesKey))
  const nonce = globalThis.crypto.getRandomValues(new Uint8Array(12))
  const sealed = new Uint8Array(
    await subtle.encrypt(
      {
        name: 'AES-GCM',
        iv: nonce,
        additionalData: new TextEncoder().encode(associatedData),
        tagLength: 128,
      },
      aesKey,
      new TextEncoder().encode(value),
    ),
  )
  const wrapped = new Uint8Array(await subtle.encrypt({ name: 'RSA-OAEP' }, recipient, rawKey))
  rawKey.fill(0)

  return {
    keyId,
    wrappedKey: toBase64(wrapped),
    nonce: toBase64(nonce),
    ciphertext: toBase64(sealed.subarray(0, sealed.length - 16)),
    tag: toBase64(sealed.subarray(sealed.length - 16)),
  }
}

export const parseSecretsPublicKey = (value: unknown): SecretsPublicKey => {
  if (
    !isRecord(value) ||
    typeof value['keyId'] !== 'string' ||
    typeof value['algorithm'] !== 'string' ||
    typeof value['publicKey'] !== 'string' ||
    value['keyId'].trim() === '' ||
    value['publicKey'].trim() === ''
  ) {
    throw new Error('Secrets public key response was invalid')
  }
  return {
    keyId: value['keyId'],
    algorithm: value['algorithm'],
    publicKey: value['publicKey'],
  }
}

const toBase64 = (bytes: Uint8Array): string => {
  let binary = ''
  for (const byte of bytes) {
    binary += String.fromCharCode(byte)
  }
  return btoa(binary)
}

const fromBase64 = (value: string): Uint8Array => {
  const binary = atob(value)
  const bytes = new Uint8Array(binary.length)
  for (let i = 0; i < binary.length; i += 1) {
    bytes[i] = binary.charCodeAt(i)
  }
  return bytes
}

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value)
