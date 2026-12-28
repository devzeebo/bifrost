// Sample board shared by every mockup. Shapes mirror WorkItemSummary.
window.board = {
  needsYou: [
    {
      id: '7a3f19c2', headline: 'Add dark mode toggle to settings', workflow: 'Plan · Gate · Implement',
      gate: 'Review plan', waiting: '42m', step: 'step 3: Review plan',
      ask: 'Plan has 4 tasks touching settings page, theme store and e2e tests.',
    },
    {
      id: 'c81d0e44', headline: 'Bump Marten to 8.x', workflow: 'Clone · Implement · PR',
      gate: 'PR approval', waiting: '3h', step: 'step 5: PR approval', child: 'Open PR',
      ask: 'PR #212 is open and checks passed. Waiting for an approving review.',
    },
    {
      id: '0b92aa17', headline: 'Fix flaky secrets test', workflow: 'Implement', hold: true,
      waiting: '8m', step: 'worker hold',
      ask: 'Worker paused: "Two candidate fixes; which one should I take?"',
    },
  ],
  failed: [
    { id: '5e0c7d21', headline: 'Migrate usage page to new quota API', workflow: 'Clone · Implement · PR', ago: '12m', reason: 'implement: harness timed out after 30m' },
    { id: '9f41b3e0', headline: 'Docs: delegate workflow format', workflow: 'Implement', ago: '2h', reason: 'gate script threw: decision file malformed' },
  ],
  underWay: [
    { id: '3c7e2b90', headline: 'Add SSH key rotation', workflow: 'Plan · Gate · Implement', step: 'step 2: Plan', elapsed: '6m' },
    { id: 'aa01f5d3', headline: 'Refactor gate signals', workflow: 'Implement', step: 'step 1: Implement', elapsed: '19m' },
    { id: 'e4d29c71', headline: 'Upgrade TanStack Router', workflow: 'Clone · Implement · PR', step: 'step 4: Push', elapsed: '41m' },
    { id: '61bb7e08', headline: 'Codegraph reindex job', workflow: 'Script', step: 'running', elapsed: '2m' },
  ],
  notStarted: [
    { id: 'f0c3a912', headline: 'Audit docker refs', workflow: 'Script', queued: '4m' },
    { id: '28e7d6b4', headline: 'Add retry to webhook sender', workflow: 'Implement', queued: '9m' },
    { id: 'b51f0a3c', headline: 'Theme tokens cleanup', workflow: 'Implement', queued: '1h' },
  ],
  finished: [
    { id: 'd7720ac5', headline: 'Pin node image digest', workflow: 'Implement', ago: '20m' },
    { id: '4a9e13f6', headline: 'Remove DooD remaps', workflow: 'Clone · Implement · PR', ago: '1h' },
  ],
}

window.toast = (frame, text) => {
  const el = frame.querySelector('.toast')
  if (!el) return
  el.textContent = text
  el.style.display = 'block'
  clearTimeout(el._t)
  el._t = setTimeout(() => { el.style.display = 'none' }, 1600)
}

window.esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c])
