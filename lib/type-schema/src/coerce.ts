import { fromJsonSchema } from './fromJsonSchema.ts'
import { normalizeTypeScript, TypeSchemaParseError } from './parse.ts'
import type { JsonSchema } from './toJsonSchema.ts'

/**
 * Coerce a stored schema value (legacy JSON Schema or TypeScript type string)
 * into a normalized TypeScript type expression.
 */
export const coerceToTypeScript = (value: unknown): string => {
  if (typeof value === 'string') {
    return normalizeTypeScript(value)
  }
  if (typeof value === 'boolean') {
    return fromJsonSchema(value)
  }
  if (value !== null && typeof value === 'object' && !Array.isArray(value)) {
    return fromJsonSchema(value as JsonSchema)
  }
  throw new TypeSchemaParseError('Schema must be a TypeScript type string or JSON Schema')
}
