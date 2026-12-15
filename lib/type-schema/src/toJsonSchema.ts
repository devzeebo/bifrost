import type { TypeNode } from './ast.ts'
import { parseType } from './parse.ts'

export type JsonSchema =
  | boolean
  | {
      readonly type?: string | readonly string[]
      readonly properties?: Readonly<Record<string, JsonSchema>>
      readonly required?: readonly string[]
      readonly additionalProperties?: boolean | JsonSchema
      readonly items?: JsonSchema
      readonly prefixItems?: readonly JsonSchema[]
      readonly const?: string | number | boolean | null
      readonly enum?: readonly (string | number | boolean | null)[]
      readonly anyOf?: readonly JsonSchema[]
      readonly oneOf?: readonly JsonSchema[]
      readonly allOf?: readonly JsonSchema[]
      readonly [key: string]: unknown
    }

const literalSchema = (value: string | number | boolean | null): JsonSchema => ({
  const: value,
})

const withDescription = (schema: JsonSchema, description: string | undefined): JsonSchema => {
  if (description === undefined || schema === false) {
    return schema
  }
  if (schema === true) {
    return { description }
  }
  return { ...schema, description }
}

const unionSchema = (members: readonly TypeNode[]): JsonSchema => {
  const schemas = members.map(typeToJsonSchema)
  const nullOnly = schemas.filter((s) => typeof s === 'object' && s !== null && s.const === null)
  const nonNull = schemas.filter((s) => !(typeof s === 'object' && s !== null && s.const === null))

  // Collapse primitive | null into type arrays when possible
  if (nullOnly.length === 1 && nonNull.length === 1) {
    const other = nonNull[0]!
    if (typeof other === 'object' && other !== null && typeof other.type === 'string' && Object.keys(other).length === 1) {
      return { type: [other.type, 'null'] }
    }
  }

  if (schemas.length === 1) {
    return schemas[0]!
  }
  return { anyOf: schemas }
}

/** Convert a type AST to JSON Schema. */
export const typeToJsonSchema = (type: TypeNode): JsonSchema => {
  switch (type.kind) {
    case 'unknown':
      return true
    case 'never':
      return false
    case 'null':
      return literalSchema(null)
    case 'primitive':
      return { type: type.name }
    case 'objectKeyword':
      return { type: 'object' }
    case 'literal':
      return literalSchema(type.value)
    case 'union':
      return unionSchema(type.members)
    case 'array':
      return { type: 'array', items: typeToJsonSchema(type.element) }
    case 'tuple':
      return {
        type: 'array',
        prefixItems: type.elements.map(typeToJsonSchema),
      }
    case 'record':
      return {
        type: 'object',
        additionalProperties: typeToJsonSchema(type.value),
      }
    case 'repository':
      return repositoryJsonSchema()
    case 'documented':
      return withDescription(typeToJsonSchema(type.type), type.description)
    case 'object': {
      const properties: Record<string, JsonSchema> = {}
      const required: string[] = []
      for (const property of type.properties) {
        properties[property.name] = withDescription(
          typeToJsonSchema(property.type),
          property.description,
        )
        if (!property.optional) {
          required.push(property.name)
        }
      }
      const schema: {
        type: 'object'
        properties: Record<string, JsonSchema>
        required?: string[]
        additionalProperties: boolean | JsonSchema
      } = {
        type: 'object',
        properties,
        additionalProperties:
          type.indexSignature === undefined ? false : typeToJsonSchema(type.indexSignature),
      }
      if (required.length > 0) {
        schema.required = required
      }
      return schema
    }
    default: {
      const _exhaustive: never = type
      return _exhaustive
    }
  }
}

/** Runtime shape of `Repository` after expansion from a stored UUID. */
export const repositoryJsonSchema = (): JsonSchema => ({
  type: 'object',
  properties: {
    id: { type: 'string' },
    name: { type: 'string' },
    url: { type: 'string' },
    defaultBranch: { type: 'string' },
  },
  required: ['id', 'name', 'url', 'defaultBranch'],
  additionalProperties: false,
})

/** Parse a TypeScript type expression and convert it to JSON Schema. */
export const toJsonSchema = (typescript: string): JsonSchema =>
  typeToJsonSchema(parseType(typescript))
