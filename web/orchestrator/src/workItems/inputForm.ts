import { coerceToTypeScript, parseType, type PropertyNode, type TypeNode } from '@orchestraion/type-schema'
import { isWorkItemInputNode } from '../workflows/drawing'
import type { WorkflowDrawing } from '../workflows/types'

export type LiteralValue = string | number | boolean | null

/** How a type is edited in the form. */
export type FieldShape =
  | { readonly shape: 'text'; readonly numeric: boolean }
  | { readonly shape: 'bool' }
  | { readonly shape: 'choice'; readonly options: readonly LiteralValue[] }
  | { readonly shape: 'object'; readonly properties: readonly PropertyNode[] }
  | { readonly shape: 'array'; readonly element: TypeNode }
  | { readonly shape: 'nullable'; readonly inner: TypeNode }
  /** Registered repository picker; form value is the repository UUID string. */
  | { readonly shape: 'repository' }
  /** Anything that cannot be rendered as fields is edited as raw JSON. */
  | { readonly shape: 'json'; readonly initial: string }

/**
 * Plain nested form data, addressable by TanStack Form paths (`input.address.street`,
 * `input.tags[0]`). By shape:
 * - text / number / json / repository: string (repository is a UUID)
 * - bool: boolean when required; `''`, `'true'` or `'false'` when optional
 * - choice: the option index as a string, or `''`
 * - array: array of values
 * - object: record of values
 * - nullable: `{ isNull, value }`
 */
export type FormValue =
  | string
  | boolean
  | readonly FormValue[]
  | { readonly [key: string]: FormValue }

export type InputFormValues = { readonly input: FormValue }

/** Field path to a short message for the input beside it. */
export type FieldErrors = Record<string, string>

export const ROOT_PATH = 'input'

const isLiteralLike = (type: TypeNode): boolean => type.kind === 'literal' || type.kind === 'null'

const literalOf = (type: TypeNode): LiteralValue =>
  type.kind === 'literal' ? type.value : null

/** Reads the work-item-input node's `inputSchema`; `unknown` when absent or unparsable. */
export const readInputType = (drawing: WorkflowDrawing): TypeNode => {
  const node = drawing.nodes.find(isWorkItemInputNode)
  const spec = node?.definition?.spec
  if (!spec || typeof spec !== 'object' || Array.isArray(spec) || !('inputSchema' in spec)) {
    return { kind: 'unknown' }
  }
  try {
    return parseType(coerceToTypeScript((spec as { inputSchema: unknown }).inputSchema))
  } catch {
    return { kind: 'unknown' }
  }
}

export const resolveShape = (type: TypeNode): FieldShape => {
  switch (type.kind) {
    case 'primitive':
      return type.name === 'boolean'
        ? { shape: 'bool' }
        : { shape: 'text', numeric: type.name === 'number' }
    case 'literal':
    case 'null':
      return { shape: 'choice', options: [literalOf(type)] }
    case 'array':
      return { shape: 'array', element: type.element }
    case 'object':
      return type.indexSignature === undefined
        ? { shape: 'object', properties: type.properties }
        : { shape: 'json', initial: '{}' }
    case 'union': {
      if (type.members.every(isLiteralLike)) {
        return { shape: 'choice', options: type.members.map(literalOf) }
      }
      const nonNull = type.members.filter((member) => member.kind !== 'null')
      if (nonNull.length === 1 && nonNull.length < type.members.length) {
        return { shape: 'nullable', inner: nonNull[0]! }
      }
      return { shape: 'json', initial: '' }
    }
    case 'repository':
      return { shape: 'repository' }
    case 'record':
    case 'objectKeyword':
    case 'unknown':
      return { shape: 'json', initial: '{}' }
    case 'tuple':
      return { shape: 'json', initial: '[]' }
    case 'never':
      return { shape: 'json', initial: '' }
    default: {
      const _exhaustive: never = type
      return _exhaustive
    }
  }
}

/** Blank value for a type. `optional` only changes booleans, which gain an unset state. */
export const defaultValue = (type: TypeNode, optional = false): FormValue => {
  const shape = resolveShape(type)
  switch (shape.shape) {
    case 'text':
    case 'repository':
      return ''
    case 'bool':
      return optional ? '' : false
    case 'choice':
      return shape.options.length === 1 ? '0' : ''
    case 'object': {
      const fields: Record<string, FormValue> = {}
      for (const property of shape.properties) {
        fields[property.name] = defaultValue(property.type, property.optional)
      }
      return fields
    }
    case 'array':
      return []
    case 'nullable':
      return { isNull: false, value: defaultValue(shape.inner) }
    case 'json':
      return shape.initial
  }
}

export const defaultValues = (type: TypeNode): InputFormValues => ({
  input: defaultValue(type),
})

const isRecord = (value: FormValue | undefined): value is { readonly [key: string]: FormValue } =>
  typeof value === 'object' && !Array.isArray(value)

const asText = (value: FormValue | undefined): string => (typeof value === 'string' ? value : '')

/** True when nothing has been entered for the field. */
export const isEmptyValue = (type: TypeNode, value: FormValue | undefined): boolean => {
  const shape = resolveShape(type)
  switch (shape.shape) {
    case 'text':
    case 'repository':
    case 'choice':
    case 'json':
      return asText(value).trim() === ''
    case 'bool':
      return value === undefined || value === ''
    case 'array':
      return !Array.isArray(value) || value.length === 0
    case 'nullable':
      return !isRecord(value) || (value['isNull'] !== true && isEmptyValue(shape.inner, value['value']))
    case 'object': {
      const fields = isRecord(value) ? value : {}
      return shape.properties.every((property) => isEmptyValue(property.type, fields[property.name]))
    }
  }
}

const childPath = (parent: string, name: string): string => `${parent}.${name}`
const itemPath = (parent: string, index: number): string => `${parent}[${index}]`

const REQUIRED = 'Required'

/** Validates the whole value tree, collecting every error instead of stopping at the first. */
export const validateInput = (type: TypeNode, values: InputFormValues): FieldErrors => {
  const errors: FieldErrors = {}
  validateValue(type, values.input, ROOT_PATH, errors)
  return errors
}

const validateValue = (
  type: TypeNode,
  value: FormValue | undefined,
  path: string,
  errors: FieldErrors,
): void => {
  const shape = resolveShape(type)
  switch (shape.shape) {
    case 'text': {
      const text = asText(value)
      if (text.trim() === '') {
        errors[path] = REQUIRED
      } else if (shape.numeric && !Number.isFinite(Number(text))) {
        errors[path] = 'Must be a number'
      }
      return
    }
    case 'repository': {
      if (asText(value).trim() === '') {
        errors[path] = REQUIRED
      }
      return
    }
    case 'bool':
      return
    case 'choice': {
      const index = Number(asText(value))
      if (asText(value) === '' || !Number.isInteger(index) || index >= shape.options.length) {
        errors[path] = REQUIRED
      }
      return
    }
    case 'object': {
      const fields = isRecord(value) ? value : {}
      for (const property of shape.properties) {
        const field = fields[property.name]
        // An optional property is only validated when something was entered for it.
        if (property.optional && isEmptyValue(property.type, field)) {
          continue
        }
        validateValue(property.type, field, childPath(path, property.name), errors)
      }
      return
    }
    case 'array': {
      const items = Array.isArray(value) ? value : []
      items.forEach((item, index) => validateValue(shape.element, item, itemPath(path, index), errors))
      return
    }
    case 'nullable': {
      if (!isRecord(value) || value['isNull'] === true) {
        return
      }
      validateValue(shape.inner, value['value'], childPath(path, 'value'), errors)
      return
    }
    case 'json': {
      const text = asText(value)
      if (text.trim() === '') {
        errors[path] = REQUIRED
        return
      }
      try {
        JSON.parse(text)
      } catch {
        errors[path] = 'Must be valid JSON'
      }
      return
    }
  }
}

/** Builds the JSON to submit. Assumes `validateInput` found no errors. */
export const toPayload = (type: TypeNode, values: InputFormValues): unknown =>
  payloadOf(type, values.input)

const payloadOf = (type: TypeNode, value: FormValue | undefined): unknown => {
  const shape = resolveShape(type)
  switch (shape.shape) {
    case 'text':
      return shape.numeric ? Number(asText(value)) : asText(value)
    case 'repository':
      return asText(value)
    case 'bool':
      return value === true || value === 'true'
    case 'choice':
      return shape.options[Number(asText(value))]
    case 'object': {
      const fields = isRecord(value) ? value : {}
      const result: Record<string, unknown> = {}
      for (const property of shape.properties) {
        const field = fields[property.name]
        // An optional property is only sent when something was entered for it.
        if (property.optional && isEmptyValue(property.type, field)) {
          continue
        }
        result[property.name] = payloadOf(property.type, field)
      }
      return result
    }
    case 'array':
      return (Array.isArray(value) ? value : []).map((item) => payloadOf(shape.element, item))
    case 'nullable':
      return !isRecord(value) || value['isNull'] === true ? null : payloadOf(shape.inner, value['value'])
    case 'json':
      return JSON.parse(asText(value)) as unknown
  }
}

/** `workItemID` becomes `Work Item ID`; `snake_case` becomes `Snake Case`. */
export const humanizeLabel = (name: string): string =>
  name
    .replace(/[_-]+/g, ' ')
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
    .replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2')
    .trim()
    .split(/\s+/)
    .map((word) => word.charAt(0).toUpperCase() + word.slice(1))
    .join(' ')

/** Label for one array element: `Tags` gives `Tag 1`, `Tag 2`. */
export const itemLabel = (label: string, index: number): string => {
  const singular = /[^s]s$/i.test(label) ? label.slice(0, -1) : label
  return `${singular} ${index + 1}`
}

export const pathOf = {
  child: childPath,
  item: itemPath,
}
