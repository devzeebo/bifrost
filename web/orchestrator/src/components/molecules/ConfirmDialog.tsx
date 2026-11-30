import { useId, useRef } from 'react'
import { useDialogFocusTrap } from './dialogFocus'

type ConfirmDialogProps = {
  readonly title: string
  readonly message: string
  readonly confirmLabel?: string
  readonly cancelLabel?: string
  readonly busy?: boolean
  readonly danger?: boolean
  readonly onConfirm: () => void
  readonly onCancel: () => void
}

export const ConfirmDialog = ({
  title,
  message,
  confirmLabel = 'Confirm',
  cancelLabel = 'Cancel',
  busy = false,
  danger = false,
  onConfirm,
  onCancel,
}: ConfirmDialogProps) => {
  const dialogRef = useRef<HTMLDivElement>(null)
  const titleId = useId()
  useDialogFocusTrap(dialogRef, { busy, onCancel })

  return (
    <div
      ref={dialogRef}
      role="dialog"
      aria-modal="true"
      aria-labelledby={titleId}
      className="fixed inset-0 z-50 flex items-center justify-center bg-ink/80 px-4"
    >
      <div className="flex w-full max-w-md flex-col gap-5 border border-line bg-surface px-5 py-6">
        <div className="flex flex-col gap-2">
          <h2 id={titleId} className="text-lg text-fg">
            {title}
          </h2>
          <p className="text-sm text-muted">{message}</p>
        </div>
        <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
          <button
            type="button"
            disabled={busy}
            onClick={onConfirm}
            className={
              danger
                ? 'border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50'
                : 'border border-line px-4 py-2 text-xs tracking-[0.16em] text-fg uppercase disabled:opacity-50'
            }
          >
            {confirmLabel}
          </button>
          <button
            type="button"
            disabled={busy}
            onClick={onCancel}
            className="border border-line px-4 py-2 text-xs tracking-[0.16em] text-muted uppercase disabled:opacity-50"
          >
            {cancelLabel}
          </button>
        </div>
      </div>
    </div>
  )
}
