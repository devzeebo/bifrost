import type { PropertyNode, TypeNode } from './ast.ts'

export type FormatStyle = 'minify' | 'pretty'

const formatPropertyName = (name: string): string =>
  /^[A-Za-z_$][A-Za-z0-9_$]*$/.test(name) ? name : JSON.stringify(name)

const needsParensForArray = (type: TypeNode): boolean =>
  type.kind === 'union' || type.kind === 'documented'

const isMultiline = (formatted: string): boolean => formatted.includes('\n')

const indentBlock = (formatted: string, indent: number): string => {
  const pad = ' '.repeat(indent)
  return formatted
    .split('\n')
    .map((line) => (line.length === 0 ? line : `${pad}${line}`))
    .join('\n')
}

const formatLiteral = (value: string | number | boolean): string =>
  typeof value === 'string' ? JSON.stringify(value) : String(value)

const formatJsDocMinify = (description: string): string => `/** ${description} */`

const formatJsDocPretty = (description: string, indent: number): string => {
  const pad = ' '.repeat(indent)
  if (!description.includes('\n')) {
    return `${pad}/** ${description} */`
  }
  const lines = description.split('\n')
  const body = lines.map((line) => `${pad} * ${line}`).join('\n')
  return `${pad}/**\n${body}\n${pad} */`
}

const formatPropertyMinify = (property: PropertyNode): string => {
  const docs =
    property.description === undefined ? '' : formatJsDocMinify(property.description)
  return `${docs}${formatPropertyName(property.name)}${property.optional ? '?' : ''}:${formatType(property.type, 'minify')}`
}

const formatPropertyPretty = (property: PropertyNode, indent: number): string => {
  const typeText = formatType(property.type, 'pretty', indent)
  const nameLine = `${formatPropertyName(property.name)}${property.optional ? '?' : ''}: ${typeText}`
  if (property.description === undefined) {
    return nameLine
  }
  return `${formatJsDocPretty(property.description, 0)}\n${nameLine}`
}

const formatObjectMinify = (type: Extract<TypeNode, { kind: 'object' }>): string => {
  const parts = type.properties.map(formatPropertyMinify)
  if (type.indexSignature !== undefined) {
    parts.push(`[key:string]:${formatType(type.indexSignature, 'minify')}`)
  }
  if (parts.length === 0) {
    return '{}'
  }
  return `{${parts.join(';')}}`
}

const formatObjectPretty = (
  type: Extract<TypeNode, { kind: 'object' }>,
  indent: number,
): string => {
  const parts = type.properties.map((property) => formatPropertyPretty(property, indent + 2))
  if (type.indexSignature !== undefined) {
    parts.push(`[key: string]: ${formatType(type.indexSignature, 'pretty', indent + 2)}`)
  }
  if (parts.length === 0) {
    return '{}'
  }
  const pad = ' '.repeat(indent + 2)
  const closing = ' '.repeat(indent)
  const body = parts
    .map((part) =>
      part
        .split('\n')
        .map((line) => `${pad}${line}`)
        .join('\n') + ';',
    )
    .join('\n')
  return `{\n${body}\n${closing}}`
}

const formatUnion = (
  members: readonly TypeNode[],
  style: FormatStyle,
  indent: number,
): string => {
  const formatted = members.map((member) => formatType(member, style, indent))
  if (style === 'minify') {
    return formatted.join('|')
  }
  if (formatted.some(isMultiline)) {
    return formatted.join('\n| ')
  }
  return formatted.join(' | ')
}

const formatArray = (element: TypeNode, style: FormatStyle, indent: number): string => {
  const inner = formatType(element, style, indent)
  const wrapped = needsParensForArray(element) || isMultiline(inner) ? `(${inner})` : inner
  return `${wrapped}[]`
}

const formatTuple = (
  elements: readonly TypeNode[],
  style: FormatStyle,
  indent: number,
): string => {
  const parts = elements.map((element) => formatType(element, style, indent))
  if (style === 'minify') {
    return `[${parts.join(',')}]`
  }
  if (parts.some(isMultiline)) {
    const pad = ' '.repeat(indent + 2)
    const closing = ' '.repeat(indent)
    return `[\n${parts.map((part) => `${pad}${part}`).join(',\n')}\n${closing}]`
  }
  return `[${parts.join(', ')}]`
}

const formatRecord = (value: TypeNode, style: FormatStyle, indent: number): string => {
  const inner = formatType(value, style, indent)
  if (style === 'minify') {
    return `Record<string,${inner}>`
  }
  if (isMultiline(inner)) {
    return `Record<\n  string,\n${indentBlock(inner, indent + 2)}\n>`
  }
  return `Record<string, ${inner}>`
}

const formatDocumented = (
  description: string,
  type: TypeNode,
  style: FormatStyle,
  indent: number,
): string => {
  const inner = formatType(type, style, indent)
  if (style === 'minify') {
    return `${formatJsDocMinify(description)}${inner}`
  }
  if (!description.includes('\n') && !isMultiline(inner)) {
    return `${formatJsDocMinify(description)} ${inner}`
  }
  return `${formatJsDocPretty(description, indent)}\n${indentBlock(inner, indent)}`
}

/** Format a type AST as a TypeScript type expression. */
export const formatType = (
  type: TypeNode,
  style: FormatStyle = 'minify',
  indent = 0,
): string => {
  switch (type.kind) {
    case 'unknown':
      return 'unknown'
    case 'never':
      return 'never'
    case 'null':
      return 'null'
    case 'primitive':
      return type.name
    case 'objectKeyword':
      return 'object'
    case 'literal':
      return formatLiteral(type.value)
    case 'union':
      return formatUnion(type.members, style, indent)
    case 'array':
      return formatArray(type.element, style, indent)
    case 'tuple':
      return formatTuple(type.elements, style, indent)
    case 'record':
      return formatRecord(type.value, style, indent)
    case 'repository':
      return 'Repository'
    case 'object':
      return style === 'minify' ? formatObjectMinify(type) : formatObjectPretty(type, indent)
    case 'documented':
      return formatDocumented(type.description, type.type, style, indent)
    default: {
      const _exhaustive: never = type
      return _exhaustive
    }
  }
}
