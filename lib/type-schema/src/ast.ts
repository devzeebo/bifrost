export type PrimitiveName = 'string' | 'number' | 'boolean'

export type TypeNode =
  | { readonly kind: 'unknown' }
  | { readonly kind: 'never' }
  | { readonly kind: 'primitive'; readonly name: PrimitiveName }
  | { readonly kind: 'objectKeyword' }
  | { readonly kind: 'null' }
  | { readonly kind: 'literal'; readonly value: string | number | boolean }
  | { readonly kind: 'union'; readonly members: readonly TypeNode[] }
  | { readonly kind: 'array'; readonly element: TypeNode }
  | { readonly kind: 'tuple'; readonly elements: readonly TypeNode[] }
  | {
      readonly kind: 'object'
      readonly properties: readonly PropertyNode[]
      readonly indexSignature?: TypeNode
    }
  | { readonly kind: 'record'; readonly value: TypeNode }
  /** Registered Projects repository; runtime value is `{id,name,url,defaultBranch}`, form/storage is a UUID string. */
  | { readonly kind: 'repository' }
  /** JSDoc description attached to a type expression (e.g. documented string). */
  | { readonly kind: 'documented'; readonly description: string; readonly type: TypeNode }

export type PropertyNode = {
  readonly name: string
  readonly optional: boolean
  readonly type: TypeNode
  readonly description?: string
}
