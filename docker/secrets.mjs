import { webcrypto } from 'node:crypto'
import net from 'node:net'

const defaultSocketPath = '/run/orchestraion/secrets.sock'
const subtle = webcrypto.subtle
const rsaAlgorithm = {
  name: 'RSA-OAEP',
  modulusLength: 2048,
  publicExponent: new Uint8Array([1, 0, 1]),
  hash: 'SHA-256',
}

/**
 * Fetch a named secret and pass the cleartext to `handler`.
 * `withSecret(name, handler)` uses global secrets.
 * `withSecret(name, { projectId }, handler)` prefers a project secret, then the global.
 */
export async function withSecret(name, optionsOrHandler, maybeHandler) {
  const { options, handler } = resolveCall(name, optionsOrHandler, maybeHandler)
  const socketPath = process.env.ORCHESTRAION_SECRETS_SOCKET?.trim() || defaultSocketPath
  const value = await requestSecret(socketPath, options.name, options.projectId)
  return await handler(value)
}

function resolveCall(name, optionsOrHandler, maybeHandler) {
  if (typeof name !== 'string' || name.trim() === '') {
    throw new Error('secret name is required')
  }

  if (typeof optionsOrHandler === 'function' && maybeHandler === undefined) {
    return { options: { name: name.trim() }, handler: optionsOrHandler }
  }

  if (typeof maybeHandler !== 'function') {
    throw new Error('withSecret requires a handler function')
  }

  if (
    optionsOrHandler !== undefined &&
    optionsOrHandler !== null &&
    (typeof optionsOrHandler !== 'object' || Array.isArray(optionsOrHandler))
  ) {
    throw new Error('withSecret options must be an object')
  }

  const projectId =
    optionsOrHandler && typeof optionsOrHandler.projectId === 'string'
      ? optionsOrHandler.projectId.trim()
      : undefined

  return {
    options: {
      name: name.trim(),
      ...(projectId ? { projectId } : {}),
    },
    handler: maybeHandler,
  }
}

async function requestSecret(socketPath, name, projectId) {
  const caller = await subtle.generateKey(rsaAlgorithm, true, ['encrypt', 'decrypt'])
  const spki = Buffer.from(await subtle.exportKey('spki', caller.publicKey))
  const publicKey = spki.toString('base64')
  const envelope = await readEnvelope(socketPath, name, projectId, publicKey)
  return await openEnvelope(caller.privateKey, envelope, revealAssociatedData(name, projectId))
}

function readEnvelope(socketPath, name, projectId, publicKey) {
  return new Promise((resolve, reject) => {
    const socket = net.createConnection({ path: socketPath })
    let buffer = ''
    let settled = false

    const fail = (error) => {
      if (settled) {
        return
      }
      settled = true
      socket.destroy()
      reject(error instanceof Error ? error : new Error(String(error)))
    }

    socket.setEncoding('utf8')
    socket.on('error', fail)
    socket.on('connect', () => {
      const payload = {
        name,
        publicKey,
        ...(projectId ? { projectId } : {}),
      }
      socket.write(`${JSON.stringify(payload)}\n`)
    })
    socket.on('data', (chunk) => {
      buffer += chunk
      const newline = buffer.indexOf('\n')
      if (newline < 0) {
        return
      }
      const line = buffer.slice(0, newline)
      socket.end()
      try {
        const parsed = JSON.parse(line)
        if (parsed && typeof parsed.error === 'string' && parsed.error.trim() !== '') {
          fail(new Error(parsed.error))
          return
        }
        if (!parsed || typeof parsed.envelope !== 'object' || parsed.envelope === null) {
          fail(new Error('secret response was invalid'))
          return
        }
        settled = true
        resolve(parsed.envelope)
      } catch (error) {
        fail(error)
      }
    })
    socket.on('end', () => {
      if (!settled) {
        fail(new Error('secret socket closed before a response'))
      }
    })
  })
}

async function openEnvelope(privateKey, envelope, associatedData) {
  if (
    typeof envelope.wrappedKey !== 'string' ||
    typeof envelope.nonce !== 'string' ||
    typeof envelope.ciphertext !== 'string' ||
    typeof envelope.tag !== 'string'
  ) {
    throw new Error('secret response was invalid')
  }

  const rawKey = await subtle.decrypt(
    { name: 'RSA-OAEP' },
    privateKey,
    Buffer.from(envelope.wrappedKey, 'base64'),
  )
  const aesKey = await subtle.importKey('raw', rawKey, { name: 'AES-GCM' }, false, ['decrypt'])
  const ciphertext = Buffer.from(envelope.ciphertext, 'base64')
  const tag = Buffer.from(envelope.tag, 'base64')
  const sealed = Buffer.concat([ciphertext, tag])
  const plaintext = await subtle.decrypt(
    {
      name: 'AES-GCM',
      iv: Buffer.from(envelope.nonce, 'base64'),
      additionalData: Buffer.from(associatedData, 'utf8'),
      tagLength: 128,
    },
    aesKey,
    sealed,
  )
  return new TextDecoder().decode(plaintext)
}

function revealAssociatedData(name, projectId) {
  const scope = projectId ? canonicalProjectId(projectId) : ''
  return `reveal:${name}:${scope}`
}

function canonicalProjectId(projectId) {
  if (!/^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/.test(projectId)) {
    throw new Error('projectId must be a UUID')
  }
  return projectId.toLowerCase()
}
