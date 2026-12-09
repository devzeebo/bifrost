import { useEffect, useRef, useState } from 'react'
import type { ProjectDetail } from '../../projects/types'

const SAVE_DEBOUNCE_MS = 400

type ProjectDetailsPanelProps = {
  readonly project: ProjectDetail
  readonly onRename: (name: string) => Promise<void>
  readonly onChangeDescription: (description: string) => Promise<void>
  readonly onArchive: () => Promise<void>
  readonly onRestore: () => Promise<void>
}

/** Name and description autosave after a short debounce. Archived projects are read-only. */
export const ProjectDetailsPanel = ({
  project,
  onRename,
  onChangeDescription,
  onArchive,
  onRestore,
}: ProjectDetailsPanelProps) => {
  const [name, setName] = useState(project.name)
  const [description, setDescription] = useState(project.description)
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)
  const [actionBusy, setActionBusy] = useState(false)

  const nameRef = useRef(name)
  const descriptionRef = useRef(description)
  const lastNameRef = useRef(project.name)
  const lastDescriptionRef = useRef(project.description)
  const onRenameRef = useRef(onRename)
  const onChangeDescriptionRef = useRef(onChangeDescription)
  nameRef.current = name
  descriptionRef.current = description
  onRenameRef.current = onRename
  onChangeDescriptionRef.current = onChangeDescription

  useEffect(() => {
    if (nameRef.current === lastNameRef.current) {
      setName(project.name)
    }
    lastNameRef.current = project.name
  }, [project.name])

  useEffect(() => {
    if (descriptionRef.current === lastDescriptionRef.current) {
      setDescription(project.description)
    }
    lastDescriptionRef.current = project.description
  }, [project.description])

  useEffect(() => {
    if (project.isArchived) {
      return
    }
    const trimmed = name.trim()
    if (trimmed === project.name) {
      return
    }
    if (trimmed === '') {
      setError('Name is required.')
      return
    }

    const handle = window.setTimeout(() => {
      setSaving(true)
      setError(null)
      void onRenameRef.current(trimmed).then(
        () => {
          setSaving(false)
        },
        (err: unknown) => {
          setSaving(false)
          setError(err instanceof Error ? err.message : 'Could not update project')
        },
      )
    }, SAVE_DEBOUNCE_MS)

    return () => {
      window.clearTimeout(handle)
    }
  }, [name, project.name, project.isArchived])

  useEffect(() => {
    if (project.isArchived) {
      return
    }
    const trimmed = description.trim()
    if (trimmed === project.description) {
      return
    }

    const handle = window.setTimeout(() => {
      setSaving(true)
      setError(null)
      void onChangeDescriptionRef.current(trimmed).then(
        () => {
          setSaving(false)
        },
        (err: unknown) => {
          setSaving(false)
          setError(err instanceof Error ? err.message : 'Could not update project')
        },
      )
    }, SAVE_DEBOUNCE_MS)

    return () => {
      window.clearTimeout(handle)
    }
  }, [description, project.description, project.isArchived])

  const runAction = async (action: () => Promise<void>) => {
    setError(null)
    setActionBusy(true)
    try {
      await action()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not update project')
    } finally {
      setActionBusy(false)
    }
  }

  const readOnly = project.isArchived

  return (
    <section className="flex flex-col gap-4 border border-line bg-surface px-5 py-5">
      {project.isArchived ? (
        <p className="text-sm text-muted">This project is archived. Restore it to make changes.</p>
      ) : null}
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Name</span>
        <input
          value={name}
          disabled={readOnly}
          onChange={(event) => setName(event.target.value)}
          className="h-10 border border-line bg-ink px-3 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>
      <label className="flex flex-col gap-2">
        <span className="text-xs tracking-[0.16em] text-muted uppercase">Description</span>
        <textarea
          value={description}
          rows={3}
          disabled={readOnly}
          onChange={(event) => setDescription(event.target.value)}
          className="border border-line bg-ink px-3 py-2 text-fg outline-none focus:border-signal-dim disabled:opacity-50"
        />
      </label>
      {saving ? <p className="text-sm text-muted">Saving…</p> : null}
      {error ? <p className="text-sm text-signal">{error}</p> : null}
      <div>
        {project.isArchived ? (
          <button
            type="button"
            disabled={actionBusy}
            onClick={() => void runAction(onRestore)}
            className="border border-signal-dim px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
          >
            Restore project
          </button>
        ) : (
          <button
            type="button"
            disabled={actionBusy}
            onClick={() => void runAction(onArchive)}
            className="border border-line px-4 py-2 text-xs tracking-[0.16em] text-signal uppercase disabled:opacity-50"
          >
            Archive project
          </button>
        )}
      </div>
    </section>
  )
}
