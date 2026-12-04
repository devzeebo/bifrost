import { parseType } from '@bifrost-ai/type-schema'
import { describe, expect } from 'vitest'
import test from 'vitest-gwt'
import type { WorkflowDrawing } from '../workflows/types'
import {
  defaultValues,
  humanizeLabel,
  itemLabel,
  readInputType,
  resolveShape,
  toPayload,
  validateInput,
  type FieldErrors,
  type InputFormValues,
} from './inputForm'

describe('inputForm', () => {
  test('reads the work item input schema from a drawing', {
    given: {
      a_drawing_with_an_input_schema,
    },
    when: {
      the_input_type_is_read,
    },
    then: {
      the_type_is_the_declared_object,
    },
  })

  test('falls back to unknown without an input node', {
    given: {
      an_empty_drawing,
    },
    when: {
      the_input_type_is_read,
    },
    then: {
      the_type_is_unknown,
    },
  })

  test('default values mirror the schema', {
    given: {
      an_object_type,
    },
    when: {
      default_values_are_created,
    },
    then: {
      the_values_are_blank,
    },
  })

  test('builds nested payloads and omits optional fields left empty', {
    given: {
      an_object_type,
      filled_values_with_the_optional_field_empty,
    },
    when: {
      the_payload_is_built,
    },
    then: {
      the_payload_has_no_optional_field,
    },
  })

  test('reports every invalid field at once by path', {
    given: {
      an_object_type,
      values_with_several_problems,
    },
    when: {
      the_input_is_validated,
    },
    then: {
      every_problem_is_reported,
    },
  })

  test('does not validate optional fields left empty', {
    given: {
      an_object_type,
      filled_values_with_the_optional_field_empty,
    },
    when: {
      the_input_is_validated,
    },
    then: {
      there_are_no_errors,
    },
  })

  test('renders mixed unions and tuples as json', {
    given: {
      a_mixed_union_type,
    },
    when: {
      the_shape_is_resolved,
    },
    then: {
      the_shape_is_json,
    },
  })

  test('nullable types build null', {
    given: {
      a_nullable_type,
      null_values,
    },
    when: {
      the_payload_is_built,
    },
    then: {
      the_payload_is_null,
    },
  })

  test('labels are humanized', {
    when: {
      labels_are_humanized,
    },
    then: {
      labels_are_spaced_and_capitalized,
    },
  })
})

type Context = {
  drawing: WorkflowDrawing
  type: ReturnType<typeof parseType>
  values: InputFormValues
  created: InputFormValues
  payload: unknown
  errors: FieldErrors
  shape: ReturnType<typeof resolveShape>
}

const objectSource = '{ title: string; count?: number; tags: string[] }'

function a_drawing_with_an_input_schema(this: Context) {
  this.drawing = {
    id: 'w',
    name: 'w',
    connections: [],
    nodes: [
      {
        id: 'n',
        name: 'Work item',
        position: { x: 0, y: 0 },
        inputs: [],
        outputs: [],
        definition: { style: 'work-item-input', spec: { inputSchema: objectSource } },
      },
    ],
  }
}

function an_empty_drawing(this: Context) {
  this.drawing = { id: 'w', name: 'w', connections: [], nodes: [] }
}

function the_input_type_is_read(this: Context) {
  this.type = readInputType(this.drawing)
}

function the_type_is_the_declared_object(this: Context) {
  expect(this.type).toEqual(parseType(objectSource))
}

function the_type_is_unknown(this: Context) {
  expect(this.type).toEqual({ kind: 'unknown' })
}

function an_object_type(this: Context) {
  this.type = parseType(objectSource)
}

function default_values_are_created(this: Context) {
  this.created = defaultValues(this.type)
}

function the_values_are_blank(this: Context) {
  expect(this.created).toEqual({ input: { title: '', count: '', tags: [] } })
}

function filled_values_with_the_optional_field_empty(this: Context) {
  this.values = { input: { title: 'Hello', count: '', tags: ['a'] } }
}

function values_with_several_problems(this: Context) {
  this.values = { input: { title: '', count: 'abc', tags: ['ok', ''] } }
}

function the_payload_is_built(this: Context) {
  this.payload = toPayload(this.type, this.values)
}

function the_input_is_validated(this: Context) {
  this.errors = validateInput(this.type, this.values)
}

function the_payload_has_no_optional_field(this: Context) {
  expect(this.payload).toEqual({ title: 'Hello', tags: ['a'] })
}

function every_problem_is_reported(this: Context) {
  expect(this.errors).toEqual({
    'input.title': 'Required',
    'input.count': 'Must be a number',
    'input.tags[1]': 'Required',
  })
}

function there_are_no_errors(this: Context) {
  expect(this.errors).toEqual({})
}

function a_mixed_union_type(this: Context) {
  this.type = parseType('string | number')
}

function the_shape_is_resolved(this: Context) {
  this.shape = resolveShape(this.type)
}

function the_shape_is_json(this: Context) {
  expect(this.shape.shape).toBe('json')
  expect(resolveShape(parseType('[string, number]')).shape).toBe('json')
}

function a_nullable_type(this: Context) {
  this.type = parseType('string | null')
}

function null_values(this: Context) {
  this.values = { input: { isNull: true, value: '' } }
}

function the_payload_is_null(this: Context) {
  expect(this.payload).toBeNull()
}

function labels_are_humanized(this: Context) {
  this.payload = [
    humanizeLabel('workItemId'),
    humanizeLabel('userID'),
    humanizeLabel('snake_case'),
    humanizeLabel('title'),
    itemLabel('Tags', 0),
    itemLabel('Address', 1),
  ]
}

function labels_are_spaced_and_capitalized(this: Context) {
  expect(this.payload).toEqual([
    'Work Item Id',
    'User ID',
    'Snake Case',
    'Title',
    'Tag 1',
    'Address 2',
  ])
}
