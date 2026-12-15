import type { TypeNode } from './ast.ts'
import { formatType } from './format.ts'
import type { JsonSchema } from './toJsonSchema.ts'

export class TypeSchemaConvertError extends Error {
  constructor(message: string) {
    super(message)
    this.name = 'TypeSchemaConvertError'
  }
}

const isPlainObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value)

const annotationKeys = new Set([
  'title',
  'description',
  'default',
  'examples',
  '$comment',
  '$id',
  '$schema',
  '$anchor',
  '$defs',
  'definitions',
  'readOnly',
  'writeOnly',
  'deprecated',
])

const supportedKeys = new Set([
  'type',
  'properties',
  'required',
  'additionalProperties',
  'items',
  'prefixItems',
  'enum',
  'const',
  'allOf',
  'anyOf',
  'oneOf',
  ...annotationKeys,
])

const assertSupported = (schema: Record<string, unknown>): void => {
  for (const key of Object.keys(schema)) {
    if (!supportedKeys.has(key)) {
      throw new TypeSchemaConvertError(`Unsupported JSON Schema keyword '${key}'`)
    }
  }
}

const asSchemaArray = (value: unknown, keyword: string): JsonSchema[] => {
  if (!Array.isArray(value) || value.length === 0) {
    throw new TypeSchemaConvertError(`'${keyword}' must be a non-empty array`)
  }
  return value as JsonSchema[]
}

const typeFromTypeKeyword = (typeValue: unknown): TypeNode => {
  if (typeof typeValue === 'string') {
    switch (typeValue) {
      case 'string':
      case 'number':
      case 'boolean':
        return { kind: 'primitive', name: typeValue }
      case 'integer':
        return { kind: 'primitive', name: 'number' }
      case 'object':
        return { kind: 'objectKeyword' }
      case 'array':
        return { kind: 'array', element: { kind: 'unknown' } }
      case 'null':
        return { kind: 'null' }
      default:
        throw new TypeSchemaConvertError(`Unsupported JSON Schema type '${typeValue}'`)
    }
  }
  if (Array.isArray(typeValue)) {
    if (typeValue.length === 0) {
      throw new TypeSchemaConvertError("'type' array must not be empty")
    }
    return {
      kind: 'union',
      members: typeValue.map((entry) => typeFromTypeKeyword(entry)),
    }
  }
  throw new TypeSchemaConvertError("'type' must be a string or array of strings")
}

const objectFromSchema = (schema: Record<string, unknown>): TypeNode => {
  const propertiesValue = schema.properties
  const hasProperties = propertiesValue !== undefined
  const propertiesObj = hasProperties
    ? isPlainObject(propertiesValue)
      ? propertiesValue
      : null
    : {}
  if (hasProperties && propertiesObj === null) {
    throw new TypeSchemaConvertError("'properties' must be an object")
  }

  const requiredRaw = schema.required
  const required = new Set<string>()
  if (requiredRaw !== undefined) {
    if (!Array.isArray(requiredRaw) || !requiredRaw.every((name) => typeof name === 'string')) {
      throw new TypeSchemaConvertError("'required' must be an array of strings")
    }
    for (const name of requiredRaw) {
      required.add(name)
    }
  }

  const additional = schema.additionalProperties
  let indexSignature: TypeNode | undefined
  if (additional === undefined || additional === false) {
    indexSignature = undefined
  } else if (additional === true) {
    indexSignature = { kind: 'unknown' }
  } else {
    indexSignature = jsonSchemaToType(additional as JsonSchema)
  }

  const propertyNames = Object.keys(propertiesObj ?? {})
  if (propertyNames.length === 0 && !hasProperties) {
    // `{ "type": "object" }` with no properties key → bare object
    if (additional === undefined) {
      return { kind: 'objectKeyword' }
    }
    if (indexSignature !== undefined && additional !== false) {
      return { kind: 'record', value: indexSignature }
    }
    return { kind: 'object', properties: [] }
  }

  if (propertyNames.length === 0 && indexSignature !== undefined && additional !== false) {
    return { kind: 'record', value: indexSignature }
  }

  const properties = propertyNames.map((name) => {
    const propertySchema = (propertiesObj as Record<string, JsonSchema>)[name]!
    const description = readDescription(propertySchema)
    return {
      name,
      optional: !required.has(name),
      type: jsonSchemaToTypeStructural(stripDescription(propertySchema)),
      ...(description === undefined ? {} : { description }),
    }
  })

  if (
    (additional === undefined || additional === false) &&
    isRepositoryObjectShape(properties, required)
  ) {
    return { kind: 'repository' }
  }

  return {
    kind: 'object',
    properties,
    ...(indexSignature === undefined || additional === false ? {} : { indexSignature }),
  }
}

const repositoryPropertyNames = ['defaultBranch', 'id', 'name', 'url'] as const

const isRepositoryObjectShape = (
  properties: readonly { readonly name: string; readonly optional: boolean; readonly type: TypeNode }[],
  required: ReadonlySet<string>,
): boolean => {
  if (properties.length !== repositoryPropertyNames.length) {
    return false
  }
  const byName = new Map(properties.map((property) => [property.name, property]))
  for (const name of repositoryPropertyNames) {
    const property = byName.get(name)
    if (
      property === undefined ||
      property.optional ||
      !required.has(name) ||
      property.type.kind !== 'primitive' ||
      property.type.name !== 'string'
    ) {
      return false
    }
  }
  return true
}

const readDescription = (schema: JsonSchema): string | undefined => {
  if (!isPlainObject(schema) || typeof schema.description !== 'string') {
    return undefined
  }
  const trimmed = schema.description.trim()
  return trimmed === '' ? undefined : trimmed
}

const stripDescription = (schema: JsonSchema): JsonSchema => {
  if (!isPlainObject(schema) || schema.description === undefined) {
    return schema
  }
  const { description: _description, ...rest } = schema
  if (Object.keys(rest).length === 0) {
    return true
  }
  return rest
}

const withDocumentation = (description: string | undefined, type: TypeNode): TypeNode => {
  if (description === undefined) {
    return type
  }
  if (type.kind === 'documented') {
    return type
  }
  return { kind: 'documented', description, type }
}

/** Convert a JSON Schema document into a type AST. */
export const jsonSchemaToType = (schema: JsonSchema): TypeNode => {
  const description = readDescription(schema)
  return withDocumentation(description, jsonSchemaToTypeStructural(stripDescription(schema)))
}

const jsonSchemaToTypeStructural = (schema: JsonSchema): TypeNode => {
  if (schema === true) {
    return { kind: 'unknown' }
  }
  if (schema === false) {
    return { kind: 'never' }
  }
  if (!isPlainObject(schema)) {
    throw new TypeSchemaConvertError('JSON Schema must be a boolean or object')
  }

  // Empty schema object ≡ allow-all
  const keys = Object.keys(schema).filter((key) => !annotationKeys.has(key))
  if (keys.length === 0) {
    return { kind: 'unknown' }
  }

  assertSupported(schema)

  if (schema.const !== undefined) {
    const value = schema.const
    if (value === null) {
      return { kind: 'null' }
    }
    if (typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean') {
      return { kind: 'literal', value }
    }
    throw new TypeSchemaConvertError("'const' value must be a primitive or null")
  }

  if (schema.enum !== undefined) {
    if (!Array.isArray(schema.enum) || schema.enum.length === 0) {
      throw new TypeSchemaConvertError("'enum' must be a non-empty array")
    }
    return {
      kind: 'union',
      members: schema.enum.map((value) => {
        if (value === null) {
          return { kind: 'null' as const }
        }
        if (typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean') {
          return { kind: 'literal' as const, value }
        }
        throw new TypeSchemaConvertError("'enum' values must be primitives or null")
      }),
    }
  }

  if (schema.anyOf !== undefined) {
    return {
      kind: 'union',
      members: asSchemaArray(schema.anyOf, 'anyOf').map(jsonSchemaToType),
    }
  }
  if (schema.oneOf !== undefined) {
    return {
      kind: 'union',
      members: asSchemaArray(schema.oneOf, 'oneOf').map(jsonSchemaToType),
    }
  }
  if (schema.allOf !== undefined) {
    // Represent intersection conservatively as the single branch when length 1;
    // otherwise unsupported for a succinct TS form.
    const parts = asSchemaArray(schema.allOf, 'allOf')
    if (parts.length === 1) {
      return jsonSchemaToType(parts[0]!)
    }
    throw new TypeSchemaConvertError("'allOf' with multiple branches cannot be expressed as a TypeScript type in this dialect")
  }

  const typeValue = schema.type
  if (typeValue === 'array' || (Array.isArray(typeValue) && typeValue.includes('array') && typeValue.length === 1)) {
    if (schema.prefixItems !== undefined) {
      const prefix = asSchemaArray(schema.prefixItems, 'prefixItems')
      return { kind: 'tuple', elements: prefix.map(jsonSchemaToType) }
    }
    if (schema.items === undefined) {
      return { kind: 'array', element: { kind: 'unknown' } }
    }
    return { kind: 'array', element: jsonSchemaToType(schema.items as JsonSchema) }
  }

  if (
    typeValue === 'object' ||
    (typeValue === undefined &&
      (schema.properties !== undefined || schema.additionalProperties !== undefined))
  ) {
    return objectFromSchema(schema)
  }

  if (typeValue !== undefined) {
    const base = typeFromTypeKeyword(typeValue)
    // If only type keyword (plus annotations), return base
    const remaining = keys.filter((key) => key !== 'type')
    if (remaining.length === 0) {
      return base
    }
    // type + object keywords without saying type object handled above
    if (base.kind === 'objectKeyword' || (base.kind === 'union' && remaining.length > 0)) {
      // type: ["string","null"] already returned as union — shouldn't have other keys
      if (remaining.length > 0 && base.kind === 'union') {
        throw new TypeSchemaConvertError('Unsupported combination of JSON Schema keywords')
      }
    }
    if (
      schema.properties !== undefined ||
      schema.additionalProperties !== undefined ||
      schema.required !== undefined
    ) {
      return objectFromSchema(schema)
    }
    throw new TypeSchemaConvertError('Unsupported combination of JSON Schema keywords')
  }

  throw new TypeSchemaConvertError('Unable to convert JSON Schema to a TypeScript type')
}

/** Convert a JSON Schema document into a normalized TypeScript type string. */
export const fromJsonSchema = (schema: JsonSchema): string => formatType(jsonSchemaToType(schema))
