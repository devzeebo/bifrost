import type { TypeNode } from './ast.ts'
import { parseType } from './parse.ts'

/** Description on a documented wrapper, if present. */
export const typeDescription = (type: TypeNode): string | undefined =>
  type.kind === 'documented' ? type.description : undefined

const unwrap = (type: TypeNode): TypeNode =>
  type.kind === 'documented' ? type.type : type

/**
 * Harness I/O rule: leaf/union/etc. types need a JSDoc on the type itself;
 * object types need a non-empty JSDoc on every property (object-level doc optional).
 */
export const isFullyDocumented = (type: TypeNode): boolean => {
  const root = unwrap(type)
  if (root.kind === 'object') {
    return root.properties.every(
      (property) =>
        typeof property.description === 'string' && property.description.trim() !== '',
    )
  }
  return type.kind === 'documented' && type.description.trim() !== ''
}

export const isFullyDocumentedTypeScript = (typescript: string): boolean => {
  try {
    return isFullyDocumented(parseType(typescript))
  } catch {
    return false
  }
}
