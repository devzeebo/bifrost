import { useEffect, type RefObject } from 'react'

export const focusableElements = (root: HTMLElement): HTMLElement[] =>
  [
    ...root.querySelectorAll<HTMLElement>(
      'button:not([disabled]), [href], input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])',
    ),
  ]

export const useDialogFocusTrap = (
  dialogRef: RefObject<HTMLElement | null>,
  options: {
    readonly busy?: boolean
    readonly onCancel: () => void
  },
) => {
  const { busy = false, onCancel } = options

  useEffect(() => {
    const previouslyFocused =
      document.activeElement instanceof HTMLElement ? document.activeElement : null
    const root = dialogRef.current
    const focusables = root ? focusableElements(root) : []
    focusables[0]?.focus()

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault()
        if (!busy) {
          onCancel()
        }
        return
      }
      if (event.key !== 'Tab' || !root) {
        return
      }
      const items = focusableElements(root)
      const first = items[0]
      const last = items[items.length - 1]
      if (!first || !last) {
        return
      }
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault()
        last.focus()
        return
      }
      if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault()
        first.focus()
      }
    }

    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('keydown', onKeyDown)
      previouslyFocused?.focus()
    }
  }, [busy, dialogRef, onCancel])
}
