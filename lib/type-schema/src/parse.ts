import type { PropertyNode, TypeNode } from './ast.ts'
import { formatType } from './format.ts'

export class TypeSchemaParseError extends Error {
  constructor(message: string) {
    super(message)
    this.name = 'TypeSchemaParseError'
  }
}

type Token =
  | { readonly kind: 'ident'; readonly value: string }
  | { readonly kind: 'string'; readonly value: string }
  | { readonly kind: 'number'; readonly value: number }
  | { readonly kind: 'punct'; readonly value: string }
  | { readonly kind: 'jsdoc'; readonly value: string }
  | { readonly kind: 'eof' }

const punctChars = new Set(['{', '}', '[', ']', '(', ')', ':', ';', ',', '|', '?', '<', '>', '&'])

const isPunct = (token: Token, value: string): boolean =>
  token.kind === 'punct' && token.value === value

const normalizeJsDoc = (raw: string): string => {
  const trimmed = raw.trim()
  if (trimmed === '') {
    throw new TypeSchemaParseError('JSDoc comment must not be empty')
  }
  if (trimmed.includes('*/')) {
    throw new TypeSchemaParseError('JSDoc description must not contain */')
  }
  return trimmed
}

const tokenize = (input: string): Token[] => {
  const tokens: Token[] = []
  let i = 0
  while (i < input.length) {
    const ch = input[i]!
    if (/\s/.test(ch)) {
      i += 1
      continue
    }
    if (ch === '/' && input[i + 1] === '/') {
      i += 2
      while (i < input.length && input[i] !== '\n') {
        i += 1
      }
      continue
    }
    if (ch === '/' && input[i + 1] === '*') {
      const isJsDoc = input[i + 2] === '*'
      i += isJsDoc ? 3 : 2
      let body = ''
      while (i + 1 < input.length && !(input[i] === '*' && input[i + 1] === '/')) {
        body += input[i]!
        i += 1
      }
      if (i + 1 >= input.length) {
        throw new TypeSchemaParseError('Unterminated block comment in type')
      }
      i += 2
      if (isJsDoc) {
        // Strip a leading * on each line (pretty JSDoc) while keeping text.
        const cleaned = body
          .split('\n')
          .map((line) => line.replace(/^\s*\*\s?/, '').trimEnd())
          .join('\n')
          .replace(/^\n+/, '')
          .replace(/\n+$/, '')
        tokens.push({ kind: 'jsdoc', value: normalizeJsDoc(cleaned) })
      }
      continue
    }
    if (ch === '"' || ch === "'") {
      const quote = ch
      i += 1
      let value = ''
      while (i < input.length && input[i] !== quote) {
        if (input[i] === '\\' && i + 1 < input.length) {
          value += input[i + 1]!
          i += 2
          continue
        }
        value += input[i]!
        i += 1
      }
      if (i >= input.length) {
        throw new TypeSchemaParseError('Unterminated string literal in type')
      }
      i += 1
      tokens.push({ kind: 'string', value })
      continue
    }
    if (/[0-9]/.test(ch) || (ch === '-' && i + 1 < input.length && /[0-9]/.test(input[i + 1]!))) {
      let end = i + 1
      while (end < input.length && /[0-9.]/.test(input[end]!)) {
        end += 1
      }
      const raw = input.slice(i, end)
      const value = Number(raw)
      if (!Number.isFinite(value)) {
        throw new TypeSchemaParseError(`Invalid number literal '${raw}'`)
      }
      tokens.push({ kind: 'number', value })
      i = end
      continue
    }
    if (punctChars.has(ch)) {
      tokens.push({ kind: 'punct', value: ch })
      i += 1
      continue
    }
    if (/[A-Za-z_$]/.test(ch)) {
      let end = i + 1
      while (end < input.length && /[A-Za-z0-9_$]/.test(input[end]!)) {
        end += 1
      }
      tokens.push({ kind: 'ident', value: input.slice(i, end) })
      i = end
      continue
    }
    throw new TypeSchemaParseError(`Unexpected character '${ch}' in type`)
  }
  tokens.push({ kind: 'eof' })
  return tokens
}

const flattenUnion = (members: readonly TypeNode[]): TypeNode[] => {
  const out: TypeNode[] = []
  for (const member of members) {
    if (member.kind === 'union') {
      out.push(...member.members)
    } else {
      out.push(member)
    }
  }
  return out
}

const withDocumentation = (description: string | undefined, type: TypeNode): TypeNode => {
  if (description === undefined) {
    return type
  }
  if (type.kind === 'documented') {
    throw new TypeSchemaParseError('Nested JSDoc descriptions are not allowed')
  }
  return { kind: 'documented', description, type }
}

class Parser {
  private readonly tokens: Token[]
  private index = 0

  constructor(input: string) {
    this.tokens = tokenize(input)
  }

  parseTopLevel(): TypeNode {
    const type = this.parseDocumentedUnion()
    if (this.peek().kind !== 'eof') {
      throw new TypeSchemaParseError('Unexpected tokens after type expression')
    }
    return type
  }

  private peek(): Token {
    return this.tokens[this.index] ?? { kind: 'eof' }
  }

  private peekAt(offset: number): Token {
    return this.tokens[this.index + offset] ?? { kind: 'eof' }
  }

  private advance(): Token {
    const token = this.peek()
    if (token.kind !== 'eof') {
      this.index += 1
    }
    return token
  }

  private expectPunct(value: string): void {
    const token = this.advance()
    if (!isPunct(token, value)) {
      throw new TypeSchemaParseError(`Expected '${value}'`)
    }
  }

  private takeJsDoc(): string | undefined {
    const token = this.peek()
    if (token.kind !== 'jsdoc') {
      return undefined
    }
    this.advance()
    return token.value
  }

  private parseDocumentedUnion(): TypeNode {
    const description = this.takeJsDoc()
    return withDocumentation(description, this.parseUnion())
  }

  private parseUnion(): TypeNode {
    const members = [this.parseArrayPostfix()]
    while (isPunct(this.peek(), '|')) {
      this.advance()
      members.push(this.parseArrayPostfix())
    }
    return members.length === 1 ? members[0]! : { kind: 'union', members: flattenUnion(members) }
  }

  private parseArrayPostfix(): TypeNode {
    let type = this.parsePrimary()
    while (isPunct(this.peek(), '[') && isPunct(this.peekAt(1), ']')) {
      this.advance()
      this.advance()
      type = { kind: 'array', element: type }
    }
    return type
  }

  private parsePrimary(): TypeNode {
    const token = this.peek()
    if (token.kind === 'ident') {
      this.advance()
      switch (token.value) {
        case 'unknown':
        case 'any':
          return { kind: 'unknown' }
        case 'never':
          return { kind: 'never' }
        case 'string':
        case 'number':
        case 'boolean':
          return { kind: 'primitive', name: token.value }
        case 'object':
          return { kind: 'objectKeyword' }
        case 'true':
          return { kind: 'literal', value: true }
        case 'false':
          return { kind: 'literal', value: false }
        case 'null':
          return { kind: 'null' }
        case 'Array': {
          this.expectPunct('<')
          const element = this.parseDocumentedUnion()
          this.expectPunct('>')
          return { kind: 'array', element }
        }
        case 'Record': {
          this.expectPunct('<')
          const key = this.parseUnion()
          if (key.kind !== 'primitive' || key.name !== 'string') {
            throw new TypeSchemaParseError("Record key type must be 'string'")
          }
          this.expectPunct(',')
          const value = this.parseDocumentedUnion()
          this.expectPunct('>')
          return { kind: 'record', value }
        }
        case 'Repository':
          return { kind: 'repository' }
        default:
          throw new TypeSchemaParseError(`Unsupported type name '${token.value}'`)
      }
    }
    if (token.kind === 'string') {
      this.advance()
      return { kind: 'literal', value: token.value }
    }
    if (token.kind === 'number') {
      this.advance()
      return { kind: 'literal', value: token.value }
    }
    if (isPunct(token, '{')) {
      return this.parseObject()
    }
    if (isPunct(token, '[')) {
      return this.parseTuple()
    }
    if (isPunct(token, '(')) {
      this.advance()
      const inner = this.parseDocumentedUnion()
      this.expectPunct(')')
      return inner
    }
    throw new TypeSchemaParseError('Expected a type expression')
  }

  private parseObject(): TypeNode {
    this.expectPunct('{')
    const properties: PropertyNode[] = []
    let indexSignature: TypeNode | undefined

    while (!isPunct(this.peek(), '}')) {
      if (isPunct(this.peek(), '[')) {
        this.advance()
        const keyToken = this.advance()
        if (keyToken.kind !== 'ident') {
          throw new TypeSchemaParseError('Expected index signature parameter name')
        }
        this.expectPunct(':')
        const keyTypeToken = this.advance()
        if (keyTypeToken.kind !== 'ident' || keyTypeToken.value !== 'string') {
          throw new TypeSchemaParseError("Index signature key type must be 'string'")
        }
        this.expectPunct(']')
        this.expectPunct(':')
        if (indexSignature !== undefined) {
          throw new TypeSchemaParseError('Only one index signature is allowed')
        }
        indexSignature = this.parseDocumentedUnion()
      } else {
        const description = this.takeJsDoc()
        const nameToken = this.advance()
        let name: string
        if (nameToken.kind === 'ident') {
          name = nameToken.value
        } else if (nameToken.kind === 'string') {
          name = nameToken.value
        } else {
          throw new TypeSchemaParseError('Expected property name')
        }
        let optional = false
        if (isPunct(this.peek(), '?')) {
          this.advance()
          optional = true
        }
        this.expectPunct(':')
        const type = this.parseDocumentedUnion()
        properties.push({
          name,
          optional,
          type,
          ...(description === undefined ? {} : { description }),
        })
      }

      if (isPunct(this.peek(), ';') || isPunct(this.peek(), ',')) {
        this.advance()
      }
    }
    this.expectPunct('}')

    if (properties.length === 0 && indexSignature !== undefined) {
      return { kind: 'record', value: indexSignature }
    }
    return {
      kind: 'object',
      properties,
      ...(indexSignature === undefined ? {} : { indexSignature }),
    }
  }

  private parseTuple(): TypeNode {
    this.expectPunct('[')
    const elements: TypeNode[] = []
    if (!isPunct(this.peek(), ']')) {
      elements.push(this.parseDocumentedUnion())
      while (isPunct(this.peek(), ',')) {
        this.advance()
        if (isPunct(this.peek(), ']')) {
          break
        }
        elements.push(this.parseDocumentedUnion())
      }
    }
    this.expectPunct(']')
    return { kind: 'tuple', elements }
  }
}

/** Parse a TypeScript type expression into an AST. */
export const parseType = (input: string): TypeNode => {
  const trimmed = input.trim()
  if (trimmed === '') {
    throw new TypeSchemaParseError('Type expression is empty')
  }
  return new Parser(trimmed).parseTopLevel()
}

/** Parse and minify a type expression string (canonical storage form). */
export const normalizeTypeScript = (input: string): string =>
  formatType(parseType(input), 'minify')

/** Parse and pretty-print a type expression string (UI form). */
export const prettyTypeScript = (input: string): string => formatType(parseType(input), 'pretty')
