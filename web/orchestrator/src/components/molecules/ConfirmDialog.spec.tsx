import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, vi } from 'vitest'
import test, { withAspect } from 'vitest-gwt'
import { ConfirmDialog } from './ConfirmDialog'

describe('ConfirmDialog', () => {
  withAspect(reset_page, reset_page)

  test('confirm click runs onConfirm', {
    given: {},
    when: {
      the_dialog_renders,
      confirm_is_clicked,
    },
    then: {
      on_confirm_was_called,
      on_cancel_was_not_called,
    },
  })

  test('cancel click runs onCancel', {
    given: {},
    when: {
      the_dialog_renders,
      cancel_is_clicked,
    },
    then: {
      on_cancel_was_called,
      on_confirm_was_not_called,
    },
  })

  test('escape runs onCancel', {
    given: {},
    when: {
      the_dialog_renders,
      escape_is_pressed,
    },
    then: {
      on_cancel_was_called,
      on_confirm_was_not_called,
    },
  })
})

type Context = {
  onConfirm: () => void
  onCancel: () => void
}

function reset_page(this: Context) {
  cleanup()
  this.onConfirm = vi.fn()
  this.onCancel = vi.fn()
}

function the_dialog_renders(this: Context) {
  render(
    <ConfirmDialog
      title="Delete workflow"
      message="Delete this workflow?"
      confirmLabel="Delete"
      danger
      onConfirm={this.onConfirm}
      onCancel={this.onCancel}
    />,
  )
}

function confirm_is_clicked() {
  fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
}

function cancel_is_clicked() {
  fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
}

function escape_is_pressed() {
  fireEvent.keyDown(document, { key: 'Escape' })
}

function on_confirm_was_called(this: Context) {
  expect(vi.mocked(this.onConfirm)).toHaveBeenCalledOnce()
}

function on_confirm_was_not_called(this: Context) {
  expect(vi.mocked(this.onConfirm)).not.toHaveBeenCalled()
}

function on_cancel_was_called(this: Context) {
  expect(vi.mocked(this.onCancel)).toHaveBeenCalledOnce()
}

function on_cancel_was_not_called(this: Context) {
  expect(vi.mocked(this.onCancel)).not.toHaveBeenCalled()
}
