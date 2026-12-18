> Dismiss-all on the Failed column of the orchestrator work-items board: what changed and why.

# Backend (repo/net)

- `Domains/Bifrost.Orchestrator/TrackedWorkItems/Commands/HideTrackedWorkItem.cs`
  - `Validate` now allows hiding when `item.Status` is `Succeeded` **or** `Failed`.
  - Non-terminal / canceled items still get `CommandValidationException`, with the updated
    message `can only be hidden when succeeded or failed (actual '<status>')`.
  - The `expected: { status }` concurrency guard (`item.EnsureExpected`) is unchanged, so a
    stale expected status still returns 400 with the "no longer matches the expected state"
    message before the terminal-status check runs.
- No contract, event, aggregate, or projection changes: `TrackedWorkItemHidden` already
  exists, `TrackedWorkItem.Apply(TrackedWorkItemHidden)` sets `Hidden = true`, the
  `TrackedWorkItemView` projection persists it, and `ListTerminalTrackedWorkItemsHandler`
  already filters `!i.Hidden`.

# Frontend (repo/web/orchestrator)

- `src/workItems/hideTrackedWorkItem.ts` — unchanged; it already posts
  `{ id, actor: 'orchestrator-ui', reason, expected: { status } }`, which now matches failed
  items too.
- `src/workItems/useWorkItemsBoard.ts`
  - `bucketBoard` filters hidden ids out of the `failed` bucket as well as `done`.
  - The optimistic hide logic was factored into a shared `hideTerminal(item, bucket)`
    helper (`HideBucket = 'done' | 'failed'`): add id to `hiddenIds`, remove from the bucket,
    call `hideTrackedWorkItem`, and roll back both on failure. `hideDone` now delegates to it.
  - New `dismissFailed(): Promise<void>`: snapshots the current `failed` items, optimistically
    clears the column and marks all ids hidden, calls `hideTerminal(item, 'failed')` per item
    via `Promise.allSettled`, restores each item whose call rejected (single-item rollback in
    `hideTerminal`), and rethrows the first rejection so the UI can surface an error.
- `src/components/organisms/WorkItemsBoard.tsx`
  - New optional `onDismissFailed?: () => Promise<void>` prop.
  - The `Column` shape gained `onDismissAll`; the Failed column header renders a
    "Dismiss all" button (same styling family as the per-row Hide button) when the column has
    items and the handler is provided.
  - Added `dismissBusy` + `pendingDismissAll` state and a second `ConfirmDialog`
    (title "Dismiss all failed work items", message notes items can still be opened by id,
    confirm label "Dismiss", `busy` disables both dialog buttons). The shared error display
    was renamed `hideError` → `actionError` and shows the failure message when the bulk
    dismiss rejects (dialog closes, rows restored).
- `src/routes/work-items.index.tsx` — passes `onDismissFailed={board.dismissFailed}` to
  `<WorkItemsBoard>`.

# Docs/consistency sweep

- Grepped for `hide-tracked-work-item` / the old "can only be hidden when succeeded" wording
  across `net/` and `web/`: no other callers or docs depended on the Succeeded-only rule, and
  no comments/tests asserted the old message. The per-row Hide on Done and the Canceled
  subtab are untouched.

# Tests

- `net/Tests/Bifrost.Tests/Api/HideTrackedWorkItemTests.cs` (new; reuses
  `OrchestratorApiFactory` in the `orchestrator-dispatch-manual` collection):
  - `hide_tracked_failed_item_is_dismissed` — create → claim → fail → POST
    `/hide-tracked-work-item` with `expected: {status: "failed"}` → 204, then the item stops
    appearing in `QUERY /list-terminal-tracked-work-items` (hidden filter) within `WaitFor`.
  - `hide_tracked_succeeded_item_is_still_dismissed` — the existing succeeded-hide behavior
    keeps passing.
  - `hide_tracked_rejects_non_terminal_status` — hiding a pending and a canceled item → 400.
  - `hide_tracked_failed_item_rejects_stale_expected_status` — `expected: {status:
    "succeeded"}` for a failed item → 400 with the expected-state message.
- `web/orchestrator/src/workItems/useWorkItemsBoard.spec.tsx` (new): `dismissFailed` fires
  one POST `/hide-tracked-work-item` per failed item with `expected: {status: 'failed'}` and
  empties the failed column; optimistic clearing is visible before the calls resolve; when
  one POST rejects, only that item is restored, the others stay hidden, and the rejection
  propagates.
- `web/orchestrator/src/routes/work-items.dismiss-failed.spec.tsx` (new): the Failed column
  shows "Dismiss all", the ConfirmDialog opens, cancel closes it without calling the handler,
  and confirm invokes the bulk dismiss once (two hide posts) and closes the dialog; the
  failure case shows the error message and keeps the rows.
- `web/orchestrator/e2e/work-items.spec.ts`: new Playwright cases — "Dismiss all" calls the
  hide endpoint once per failed id (not for the succeeded id) and the failed rows disappear;
  a second case where the route returns 500 shows the error message and the rows remain.
