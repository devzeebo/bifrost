import { useEffect, useState } from 'react'
import {
  compareSkillVersions,
  getSkillVersion,
  listSkillVersions,
  publishSkill,
  restoreSkillVersion,
} from '../../capabilities/api'
import { diffLines } from '../../capabilities/diff'
import type {
  SkillStaleLayers,
  SkillVersionDetail,
  SkillVersionSummary,
} from '../../capabilities/types'
import { ConfirmDialog } from '../molecules/ConfirmDialog'

type DerivedSkillPanelProps = {
  readonly capabilityId: string
  readonly currentSkillVersionId: string | null
  readonly publishedSkillVersionId: string | null
  readonly skillMarkdown: string
  readonly hasUnsavedSkillDraft: boolean
  readonly isSkillStale: boolean
  readonly skillStaleLayers: SkillStaleLayers
  readonly onRestored: () => Promise<void>
  readonly onPublished: () => Promise<void>
}

export const DerivedSkillPanel = ({
  capabilityId,
  currentSkillVersionId,
  publishedSkillVersionId,
  skillMarkdown,
  hasUnsavedSkillDraft,
  isSkillStale,
  skillStaleLayers,
  onRestored,
  onPublished,
}: DerivedSkillPanelProps) => {
  const [versions, setVersions] = useState<readonly SkillVersionSummary[]>([])
  const [error, setError] = useState<string | null>(null)
  const [selected, setSelected] = useState<SkillVersionDetail | null>(null)
  const [compareLeftId, setCompareLeftId] = useState('')
  const [compareRightId, setCompareRightId] = useState('')
  const [compare, setCompare] = useState<{
    readonly left: SkillVersionDetail
    readonly right: SkillVersionDetail
  } | null>(null)
  const [busy, setBusy] = useState(false)
  const [pendingRestoreId, setPendingRestoreId] = useState<string | null>(null)
  const [confirmPublish, setConfirmPublish] = useState(false)

  const canPublish =
    !busy &&
    currentSkillVersionId !== null &&
    !hasUnsavedSkillDraft &&
    currentSkillVersionId !== publishedSkillVersionId

  const publish = async () => {
    setBusy(true)
    try {
      await publishSkill({ id: capabilityId })
      await onPublished()
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not publish skill')
    } finally {
      setBusy(false)
    }
  }

  const reload = async () => {
    try {
      setVersions(await listSkillVersions(capabilityId))
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load skill versions')
    }
  }

  useEffect(() => {
    void reload()
  }, [capabilityId])

  const openVersion = async (versionId: string) => {
    setBusy(true)
    setCompare(null)
    try {
      setSelected(await getSkillVersion(capabilityId, versionId))
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not open skill version')
    } finally {
      setBusy(false)
    }
  }

  const runCompare = async () => {
    if (!compareLeftId || !compareRightId) {
      return
    }
    setBusy(true)
    setSelected(null)
    try {
      setCompare(await compareSkillVersions(capabilityId, compareLeftId, compareRightId))
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not compare skill versions')
    } finally {
      setBusy(false)
    }
  }

  const restore = async (versionId: string) => {
    setBusy(true)
    try {
      await restoreSkillVersion({ id: capabilityId, versionId })
      await onRestored()
      await reload()
      setSelected(null)
      setCompare(null)
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not restore skill version')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="flex flex-col gap-3">
      <h2 className="text-xs tracking-[0.16em] text-muted uppercase">Derived skill</h2>
      <div className="flex flex-col gap-4 border border-line bg-surface px-5 py-6">
        <p className="text-sm text-muted">
          {versions.length === 0
            ? 'No derived skill yet. Ask chat to derive one from the criteria and evals.'
            : 'Skill draft is one view of the agreement with ask, criteria, and evals. Ask chat to derive or re-derive; layer edits draft the skill in the same proposal. Versions below are read-only.'}
        </p>

        {isSkillStale ? (
          <p className="border border-signal-dim bg-ink px-3 py-2 text-sm text-signal">
            Derived skill drifted from the agreement
            {formatStaleLayers(skillStaleLayers)}. Ask chat to re-derive — ordinary edits should
            have drafted the skill with the other layers.
          </p>
        ) : null}

        {skillMarkdown || hasUnsavedSkillDraft ? (
          <div className="flex flex-col gap-2">
            <p className="text-xs tracking-[0.12em] text-muted uppercase">Current draft</p>
            {hasUnsavedSkillDraft ? (
              <p className="text-sm text-muted">
                Draft restored from history — the next applied save records a new version.
              </p>
            ) : null}
            <pre className="whitespace-pre-wrap border border-line bg-ink px-3 py-3 text-sm text-fg">
              {skillMarkdown || '(empty)'}
            </pre>
          </div>
        ) : null}

        <div className="flex flex-col gap-3 border-t border-line pt-4">
          <p className="text-xs tracking-[0.12em] text-muted uppercase">Publish</p>
          <p className="text-sm text-muted">
            {publishStatusText({
              currentSkillVersionId,
              publishedSkillVersionId,
              hasUnsavedSkillDraft,
            })}
          </p>
          <p className="text-xs text-muted">
            Harness nodes that reference this capability without pinning a version run the
            published skill.
          </p>
          <button
            type="button"
            className="self-start border border-signal-dim px-3 py-2 text-xs tracking-[0.12em] text-signal uppercase disabled:opacity-50"
            disabled={!canPublish}
            onClick={() => setConfirmPublish(true)}
          >
            Publish
          </button>
        </div>

        {versions.length > 0 ? (
          <ul className="flex flex-col gap-2">
            {versions.map((version) => (
              <li
                key={version.versionId}
                className="flex flex-wrap items-center justify-between gap-3 border border-line px-3 py-2"
              >
                <button
                  type="button"
                  className="text-left text-sm text-fg hover:text-signal"
                  disabled={busy}
                  onClick={() => void openVersion(version.versionId)}
                >
                  {formatTimestamp(version.recordedAt)}
                  <span className="ml-2 text-xs text-muted">{shortId(version.versionId)}</span>
                </button>
                <button
                  type="button"
                  className="text-xs tracking-[0.12em] text-signal uppercase disabled:opacity-50"
                  disabled={busy}
                  onClick={() => setPendingRestoreId(version.versionId)}
                >
                  Restore
                </button>
              </li>
            ))}
          </ul>
        ) : null}

        {versions.length >= 2 ? (
          <div className="flex flex-col gap-3 border-t border-line pt-4">
            <p className="text-xs tracking-[0.16em] text-muted uppercase">Compare</p>
            <div className="flex flex-wrap gap-3">
              <label className="flex flex-col gap-1 text-xs text-muted">
                <span className="tracking-[0.12em] uppercase">Left</span>
                <select
                  value={compareLeftId}
                  onChange={(event) => setCompareLeftId(event.target.value)}
                  className="border border-line bg-ink px-2 py-2 text-sm text-fg"
                >
                  <option value="">Select…</option>
                  {versions.map((version) => (
                    <option key={version.versionId} value={version.versionId}>
                      {formatTimestamp(version.recordedAt)} ({shortId(version.versionId)})
                    </option>
                  ))}
                </select>
              </label>
              <label className="flex flex-col gap-1 text-xs text-muted">
                <span className="tracking-[0.12em] uppercase">Right</span>
                <select
                  value={compareRightId}
                  onChange={(event) => setCompareRightId(event.target.value)}
                  className="border border-line bg-ink px-2 py-2 text-sm text-fg"
                >
                  <option value="">Select…</option>
                  {versions.map((version) => (
                    <option key={version.versionId} value={version.versionId}>
                      {formatTimestamp(version.recordedAt)} ({shortId(version.versionId)})
                    </option>
                  ))}
                </select>
              </label>
              <button
                type="button"
                className="border border-signal-dim px-3 py-2 text-xs tracking-[0.12em] text-signal uppercase disabled:opacity-50"
                disabled={busy || !compareLeftId || !compareRightId}
                onClick={() => void runCompare()}
              >
                Show differences
              </button>
            </div>
          </div>
        ) : null}

        {error ? <p className="text-sm text-signal">{error}</p> : null}

        {selected ? (
          <div className="flex flex-col gap-3 border-t border-line pt-4">
            <p className="text-xs tracking-[0.16em] text-muted uppercase">
              Skill version {shortId(selected.versionId)} · read only
            </p>
            <p className="text-xs text-muted">
              Derived against capability version{' '}
              {shortId(selected.snapshot.derivedAgainstCapabilityVersionId)}
            </p>
            <pre className="whitespace-pre-wrap border border-line bg-ink px-3 py-3 text-sm text-fg">
              {selected.snapshot.markdown}
            </pre>
          </div>
        ) : null}

        {compare ? (
          <div className="flex flex-col gap-3 border-t border-line pt-4">
            <p className="text-xs tracking-[0.16em] text-muted uppercase">
              Compare {shortId(compare.left.versionId)} → {shortId(compare.right.versionId)}
            </p>
            <div className="flex flex-col gap-1 border border-line bg-ink px-3 py-3 font-mono text-sm">
              {diffLines(compare.left.snapshot.markdown, compare.right.snapshot.markdown).map(
                (row, index) => (
                  <span
                    key={`${row.kind}-${index}`}
                    className={
                      row.kind === 'added'
                        ? 'text-signal'
                        : row.kind === 'removed'
                          ? 'text-muted line-through'
                          : 'text-fg'
                    }
                  >
                    {row.kind === 'added' ? '+ ' : row.kind === 'removed' ? '- ' : '  '}
                    {row.text || ' '}
                  </span>
                ),
              )}
            </div>
          </div>
        ) : null}
      </div>
      {confirmPublish ? (
        <ConfirmDialog
          title="Publish skill"
          message="Harness nodes that use the latest published skill will run this saved version."
          confirmLabel="Publish"
          busy={busy}
          onConfirm={() => {
            setConfirmPublish(false)
            void publish()
          }}
          onCancel={() => setConfirmPublish(false)}
        />
      ) : null}
      {pendingRestoreId !== null ? (
        <ConfirmDialog
          title="Restore skill version"
          message="Restore this skill version as a new draft? History will not be rewritten."
          confirmLabel="Restore"
          danger
          busy={busy}
          onConfirm={() => {
            const versionId = pendingRestoreId
            setPendingRestoreId(null)
            void restore(versionId)
          }}
          onCancel={() => setPendingRestoreId(null)}
        />
      ) : null}
    </section>
  )
}

const formatTimestamp = (value: string) => {
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString()
}

const shortId = (value: string) => value.slice(0, 8)

const publishStatusText = (input: {
  readonly currentSkillVersionId: string | null
  readonly publishedSkillVersionId: string | null
  readonly hasUnsavedSkillDraft: boolean
}): string => {
  const { currentSkillVersionId, publishedSkillVersionId, hasUnsavedSkillDraft } = input
  if (currentSkillVersionId === null) {
    return 'No saved skill yet. Save a skill draft before publishing.'
  }
  if (hasUnsavedSkillDraft) {
    return publishedSkillVersionId === null
      ? 'Not published. Save the draft before publishing.'
      : `Published version ${shortId(publishedSkillVersionId)}. Save the draft before publishing a newer one.`
  }
  if (publishedSkillVersionId === null) {
    return 'Not published. Harness nodes that use the latest published skill fail until you publish.'
  }
  if (publishedSkillVersionId === currentSkillVersionId) {
    return `Published version ${shortId(publishedSkillVersionId)} is the current saved skill.`
  }
  return `Published version ${shortId(publishedSkillVersionId)}. A newer saved version is not published yet.`
}

const formatStaleLayers = (layers: SkillStaleLayers): string => {
  const parts: string[] = []
  if (layers.askChanged) {
    parts.push('ask changed')
  }
  if (layers.criteriaChanged) {
    parts.push('criteria changed')
  }
  if (layers.evalsChanged) {
    parts.push('evals changed')
  }
  return parts.length === 0 ? '' : ` — ${parts.join(', ')}`
}
