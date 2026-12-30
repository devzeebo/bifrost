---
name: orchestraion-workflow-edit
description: use when creating or editing OrchestrAIon workflows, nodes, or skills.
---

# Skill: Authoring OrchestrAIon workflows over the API
Use this skill when asked to create, edit, run, or debug an OrchestrAIon Workflow by
talking to its HTTP APIs — for example "build a workflow that does X", "add a
script node that Y", "run the Z workflow and show me what it produced".
OrchestrAIon's authoring surface is the API. The canvas editor reads and writes the
same artifacts; you never need it. All identifiers (workflow ids, node ids,
port ids, connection ids, work item ids) are client-generated GUIDs — you mint
them, the server never assigns them.
## Hosts
The stack runs from `orchestraion-server/docker-compose.yml`. Default host ports:
| Service      | Port | What it serves |
|--------------|------|----------------|
| `workflows`  | 8083 | Workflow authoring + run start/cancel |
| `orchestrator` | 8081 | Tracked work items (run tracking, status, cancel) |
| `work-items` | 8080 | The work-item ledger (raw items, data, metadata) |
| `skills`     | 8082 | Skill workshop (not needed for workflow authoring) |
| `secrets`    | 8085 | Named secret metadata (values are never returned over HTTP) |
| `delegate-workflows` | 8086 | Delegate workflow authoring + run start/cancel |
| `github`     | 8087 | GitHub webhook hook (`POST /hooks/github`) and webhook-rule HTTP |
No authentication. JSON bodies. Errors are ProblemDetails:
`{"status": N, "title": "...", "detail": "..."}` — always read `detail`, it
names the Node, Port, or Connection that failed.
If a call is unreachable, verify the actual mapped ports with
`docker compose -f orchestraion-server/docker-compose.yml ps` instead of assuming.
## The QUERY method — read this before your first read
Reads do **not** use GET. Every query endpoint uses the **`QUERY` HTTP
method** with a JSON body (usually `{}`):
```
curl -X QUERY http://127.0.0.1:8083/list-workflows \
  -H 'content-type: application/json' -d '{}'
```
A GET against these paths will not work. curl and fetch both support `-X QUERY`.
## The artifact model
A Workflow is a graph:
```jsonc
{
  "id": "<guid>",                      // you mint this
  "name": "Ingest reports",
  "version": 3,                        // server-assigned, read it back
  "nodes": [ <WorkflowNode>, ... ],
  "connections": [ <WorkflowConnection>, ... ]
}
```
WorkflowNode:
```jsonc
{
  "id": "<guid>",
  "name": "Summarize",
  "position": { "x": 400, "y": 200 },
  "inputs":  [ { "id": "<guid>", "name": "in",  "schema": "<TypeScript type>" } ],
  "outputs": [ { "id": "<guid>", "name": "out", "schema": "<TypeScript type>" } ],
  "definition": { "style": "script", "spec": { ... } }   // or null
}
```
- `definition.style` is one of: `"harness"`, `"script"`, `"work-item-input"`,
  `"gate"`, `"retry"`.
- `schema` on every Port is a **TypeScript type expression string** (source of
  truth). Stored **minified** (e.g. `"{title:string;count?:number}"`,
  `"string|null"`); authors may send spaced/pretty forms — the server minifies
  on save. The canvas pretty-prints for editing. The server derives JSON Schema
  operationally for linking and value checks; author and log the TypeScript form.
- WorkflowConnection: `{ "id": "<guid>", "outputPortId": "<guid>", "inputPortId": "<guid>" }`.
Exactly one `work-item-input` node per workflow. It is the graph's source:
named "Work item", one output Port named `work item` whose schema is fixed
(`"object"` — you cannot change it), no input Ports. Its
`definition.spec.inputSchema` is a TypeScript type that the attached Work Item's
data must satisfy; the default is `"unknown"` (anything allowed).
### `Repository` in `inputSchema`
Use the dialect type **`Repository`** for a registered Projects repository field,
e.g. `"{ repo: Repository }"` or `"{ repo: Repository | null }"`.
- Create Work Item shows a repository picker; the submitted / ledger value is the
  repository **UUID string**.
- When a run starts (input validation) and when the work-item-input output is
  sent to downstream nodes, each `Repository` leaf is expanded to
  `{ id: string; name: string; url: string; defaultBranch: string }`.
- Scripts should read the expanded object (e.g. `inputs["work item"].repo.url`),
  not assume a bare UUID at runtime.
### Inline nodes: `gate` and `retry`
These are **not** drafted onto workers. The workflows advance path evaluates them.

**`retry`** — coalesce join for rework loops:
- Spec: `{ "maxRetries": <positive int> }`
- Fixed ports: inputs `retry` then `input`, one output (usually `out`)
- Output value is `retry ?? input`. Each time the `retry` feeder concludes counts
  as an attempt; exceeding `maxRetries` fails the root.
- Cycles are allowed **only** when they pass through a `retry` node. When retry
  fires from the rework path, the run bumps a generation and re-issues downstream
  harness/script nodes.

**`gate`** — wait on an external condition (file, API, PR review, etc.):
- Spec: `{ "body": "<ES module exporting handler>" }` (same spirit as script bodies)
- Handler receives `{ inputs, workItemId, nodeId }` and returns
  `{ ready: boolean, outputs?: Record<string, unknown>, arm?: { source, match } }`.
  `ready: false` → poll again in **1 second**. `ready: true` → conclude only the
  output ports named in `outputs` (exclusive branching: unset ports leave
  dependents blocked). Hard throw fails the gate/root.
  While not ready, a gate may return `arm: { source, match }`. The engine publishes
  `ArmNodeWake` `{ workItemId, nodeId, source, match }` without reading `match`.
  A later platform service that owns `source` stores the arm and, on a matching
  delivery, publishes `WakeNode` `{ workItemId, nodeId }`. The engine re-runs that
  gate only while it is still waiting. `ready: false` with no `arm` keeps the poll-only wait.
- Always keeps one unbound spare input (UI + save normalize).
- Runs as a host-side Node one-shot in the workflows process (not Docker/worker).

Sample: `.workflows/plan-gate-implement/` (Plan harness → Gate → Implement,
Retry loop on reject via an external decision file).
## Rules save enforces (fail here and your save 400s)
- `name` is required.
- Node ids and port ids must be unique across the workflow.
- Cycles are refused at save **unless** they pass through a `retry` node.
- Many outputs into one input Port is refused. One output feeding many inputs
  is the ordinary branch.
- Connections must join an output Port to an input Port of compatible type.
- The `work-item-input` node's output schema is fixed; changing it is refused.
- A script/gate node with an empty `spec.body` is refused at save for gate;
  script empty body still fails at run time — always give bodies real code.
There is no validate-only call. Save *is* validation: it either lands or
returns 400 with the rule that failed. Draft freely, save, read `detail`.
## Authoring loop
Workflow definitions live in a git repository (`repository | subpath | ref`),
not in the database. Every save is a commit on the workflow's ref; each commit
is a *version*. New versions start **unpublished**; only the **published**
version is what runs.
1. `QUERY /list-workflows` on 8083 → `{ "items": [ {"id","name","source","headVersion","publishedVersion","hasUnpublishedChanges"} ] }`
2. `QUERY /get-workflow/{id}/head` on 8083 → the latest graph + `version`
   (+ `commitSha`, `isPublished`, `source`). Without `/head`, `/get-workflow/{id}`
   returns the published version. Other refs: `/get-workflow/{id}/{version number | version id | commit sha}`.
3. Modify the graph **as a whole document** (nodes + connections together).
4. `POST /save-workflow` on 8083:
```json
{
  "id": "<same guid>",
  "name": "...",
  "nodes": [ ... ],
  "connections": [ ... ],
  "expectedVersion": 3,
  "overwrite": false
}
```
- `expectedVersion` must be the `version` you last read. On `409`, re-GET the
  workflow, reapply your change to the current graph, save with the new
  version. Never set `overwrite: true` unless the owner explicitly says so.
- `save-workflow` also takes an optional `"message"` (the commit message).
- `POST /create-workflow` has the same body minus `expectedVersion`/`overwrite`,
  and a **required** `"source": {"repository","subpath","ref"}` — there is no
  default repository or ref, ask the owner where the workflow should live. Omit
  `nodes` to register a workflow directory that already exists there.
- Commits made to the ref outside OrchestrAIon show up as unpublished versions after
  `POST /sync-workflow` `{ "id": "..." }`; `QUERY /list-workflow-versions/{id}`
  lists them (newest first, with `isPublished` / `isHead`).
- `POST /publish-workflow-version` `{ "id": "...", "versionId": "..." }` makes
  a version the one that runs. Publishing changes production behavior — ask
  the owner first.
- `POST /set-workflow-source` `{ "id": "...", "source": {...} }` repoints a
  workflow at another repository, subpath, or ref.
- `POST /delete-workflow` `{ "id": "..." }` — destructive; ask the owner first.
Concurrent edits (the canvas UI, another agent) surface as 409 — that is the
system protecting both writers. Merge by re-reading, never by overwriting.
## Starting a run
A workflow must have a published version to start a run; each run snapshots
the published version it started with.
1. Mint a GUID for the root Work Item.
2. `POST /create-attached-work-item` on 8083:
```json
{
  "workItemId": "<your guid>",
  "workflowId": "<workflow guid>",
  "data": { ... },            // must satisfy the work-item-input node's inputSchema type
  "status": "pending",
  "actor": "cursor",
  "reason": "why this run exists"
}
```
3. `POST /start-attached-workflow` on 8083:
   `{ "workItemId": "<same guid>", "actor": "cursor", "reason": "..." }`
If `data` does not satisfy the workflow's input type, creation still
succeeds and the **run fails at start** with the mismatch named. To stop a
run: `POST /cancel-attached-workflow-root` on 8083 with
`{ "rootWorkItemId": "...", "actor": "cursor", "reason": "..." }`.
`actor` and `reason` are required non-empty strings on every command. Use an
honest actor (`"cursor"`) and a reason that says why.
## Reading what a run produced
There is no transcript endpoint. The run reads back through three calls:
1. Find the run's Work Items — `QUERY /list-work-items` on **8080**:
```json
{ "metadata": { "rootWorkItemId": "<root guid>" } }
```
→ `{ "items": [ {"id": "..."}, ... ] }` in issue order.
2. Per item, read its tracked status — `QUERY /get-tracked-work-item/{id}` on
   **8081** → the status word plus `metadata` carrying `nodeId`, `nodeName`,
   `rootWorkItemId`, `workflowId`, `workflowVersion`, `issuedInputs`, and
   `producedOutputs`.
3. Per item, read its ledger record — `QUERY /get-work-item/{id}` on **8080**
   → `{ "id", "data", "status", "metadata", "relationships", "isDeleted" }`.
   A succeeded Node's outputs live in `data.outputs`.
A newly minted node Work Item can 404 on the tracked read for a moment (the
ledger record exists before tracking attaches). Retry — do not treat that 404
as final.
## Node definition contracts
### script
`{ "style": "script", "spec": { "image": "orchestraion/node", "body": "<JS source>" } }`
- `spec.image` is optional and defaults to `orchestraion/node`. Accepted images are
  `orchestraion/node` and `orchestraion/node-gh`. `orchestraion/node-gh` is `orchestraion/node` plus
  the GitHub CLI. Any other value fails the node at start.
- `spec.body` is required, non-empty, and is an **ES module** that exports a
  function named `handler`. The worker stages the body as `body.mjs` on that
  run's cleanroom input (`/agent/input`). The workspace folder (`/workspace`)
  is author-owned; shared folders are allowed, and the author coordinates
  concurrent use. The image's runner (`run-script.mjs`) imports the staged
  body and calls:
```js
export async function handler(runSpec) {
  // runSpec = { workItemId, runId, data: { inputs, node }, metadata }
  // inputs carries what upstream Connections delivered, keyed by input Port name
  return { outputs: { "<port name>": value } }
}
```
- Whatever `handler` **returns** is written to `outputs.json` on that run's
  cleanroom output (`/agent/output`) — the body never writes it. Throw, or let
  the runner fail, and the node fails with the error text from stderr; exit 0
  plus a valid `outputs.json` is success.
- Port mapping, applied by the Worker Node after the run: keys of `outputs`
  may be Port names or Port GUIDs. With exactly one output Port, a bare
  return value (not wrapped in `outputs`) also maps. Each declared output
  Port's TypeScript type must be satisfied by what `outputs` carries for it; extra
  keys fail nothing; a missing value for a non-nullable Port fails the node.
  With **no** declared output Ports the return is ignored entirely.
- On success the mapped outputs land in the node Work Item's `data.outputs`.
### harness
`{ "style": "harness", "spec": { ... } }` — the spec rides through to the
harness verbatim. The run spec the harness receives is
`run-spec.json` with `data.inputs` (what upstream Connections delivered) and
`data.node` (style + spec + input/output port schemas). The first user message
is assembled from intentional input ports (names, JSDoc descriptions, values) —
not from prior-node transcripts. The harness writes `outputs.json` under the
same port-mapping contract as scripts and must exit 0. A shared workspace is
author-owned; the harness is not told about other runs in that folder.
Optional `spec.toolProfile`: `"plan"` (codegraph browse), `"implement"`
(codegraph + write_file), or `"review"` (codegraph + `pr_diff`). Omitted or
unknown → no tools. Invalid values are rejected at save. Review nodes have no
shell, GitHub CLI, or `write_file`.

**Port schemas (required at save):** every harness input and output port type
must carry JSDoc (`/** … */`) that explains the value. Object types need JSDoc
on **each property** (e.g. `{/** plan text */prompt:string}`). Leaf types need
a leading JSDoc (e.g. `/** Summary of changes */string`). Output ports must
also be **strict** concrete types (no `unknown`, bare `object`, or open
`Record<…>`). At runtime the harness composes all output ports into one strict
object and passes it as Responses API `text.format` `json_schema` on every
turn; a completing (no-tool) turn must emit JSON matching that object, which
is written straight to `outputs.json`.
### gate
`{ "style": "gate", "spec": { "body": "export async function handler({ inputs, workItemId, nodeId }) { return { ready: true, outputs: { approved: inputs.plan } } }" } }`
Inline; see “Inline nodes” above. Persist body like scripts (`body.mjs` on disk).
### retry
`{ "style": "retry", "spec": { "maxRetries": 3 } }` with ports `retry`, `input`,
and one output. Inline; see “Inline nodes” above.
### work-item-input
Reserved graph source — see the artifact model. Do not hand-build more than one.
## Delegate workflow gates
Delegate workflows (styles `work-item-input`, `execute-workflow`, `gate`,
`output`) also allow a `gate`. Unlike a workflow gate, it only waits; it does
not branch.
- Spec: `{ "body": "<ES module exporting handler>", "description"?: "<routing hint>", "pollIntervalSeconds"?: <1-3600> }`.
  On disk the body is `nodes/<nodeId>/body.mjs`, referenced from `spec.yaml` as `bodyFile`.
  `pollIntervalSeconds` (whole seconds, default 1; anything else is rejected at save) is the delay
  between script runs while the gate is not ready. Use a long one (e.g. 900) when a webhook wake
  is the normal resume and the poll is only a missed-delivery fallback.
- Ports: inputs (one spare unbound input is always kept), exactly **one** output
  (usually `out`). The output type is inherited as the union of the connected
  input types; you cannot set it.
- Handler receives `{ inputs, workItemId, nodeId }` keyed by input port name (only the port that
  triggered it carries a value) and returns
  `{ ready?: boolean, outputs?: Record<string, unknown>, navigate?: string, allowed?: string[], arm?: { source, match } }`.
  A missing `ready` means ready. `ready: false` runs the script again after `pollIntervalSeconds`.
  While not ready, return `arm: { source: "github", match: { owner, repo, pullNumber } }` to wake
  this node when that pull request delivers a webhook. The engine publishes `ArmNodeWake` and does
  not read `match`. Re-arming the same node replaces the previous match. The GitHub service verifies
  `POST /hooks/github` on port 8087 with OrchestrAIon secret `github-webhook-secret`, publishes
  `GitHubWebhookReceived`, and publishes `WakeNode` for each matching arm. Plan Gate Implement still
  waits on its decision file and returns no `arm`.
  A throw (or a non-boolean `ready`) fails the delegate root, so return `{ ready: false }` for
  transient failures (API outage, rate limit) instead of throwing. Each run has a **15 second** timeout.
- Secrets: `import { withSecret } from '/opt/orchestraion/secrets.mjs'`, then
  `withSecret(name, { projectId }, (value) => ...)` (or `withSecret(name, handler)` for a global
  secret). It is the same helper as worker scripts: every gate run gets its own secrets socket
  (`ORCHESTRAION_SECRETS_SOCKET`), and the value never goes into an environment variable. Runs are
  project-agnostic, so pass the owning project id explicitly.
  Example: `.delegate-workflows/clone-implement-pr` node "Await PR approval" reads `github-api-key`,
  arms a GitHub wake for the open pull request, and keeps a 900 second fallback poll.
- Value forwarded when ready: `outputs[<output port name>]` if the script set it
  (checked against the output type), otherwise the incoming value unchanged.
- Routing after a gate is the usual delegate rule: one outgoing connection
  advances directly, and two or more ask the LLM router. A gate's routing candidate key is its
  **node id** (an execute-workflow node's key is its workflow id, and the output's key is `output`).
- A ready gate can take routing out of the router's hands (`navigate` is only read when ready):
  - `navigate: "Fix"` goes straight to that connected node; the router is not asked.
  - `navigate: "decide", allowed: ["Fix", "Output"]` lets the router pick from only those
    (one entry navigates directly). `"decide"` is reserved and case-insensitive.
  - No `navigate` means normal routing over every outgoing connection.
  - References match the gate's outgoing targets by **node id** first, then by trimmed,
    case-insensitive **node name**. A gate's targets must have distinct names (save rejects
    duplicates).
  - Failures that end the root: a reference that matches no connected target, `"decide"` without
    `allowed`, `allowed` without `"decide"`, an empty `allowed`, or a non-string `navigate`.
  - The next step's decision has `forced: true` (reasoning `Gate '<gate>' navigated to '<target>'.`)
    when the gate chose the target; the UI labels it "Routing decision (gate)".
- Each gate pass is a step: it counts toward `maxSteps` and is recorded in
  `metadata.delegateExecutionState.steps` with `kind: "gate"` (sub-workflow
  steps have `kind: "workflow"`). While waiting, the state has
  `activeKind: "gate"` and no `activeSubWorkItemId`.
- Runs as a host-side Node one-shot (Node 18) in the delegate-workflows container, which can reach
  the internet; `fetch` is available.
## Worked example
Two-node workflow: attached data flows through a script that extracts a
title, then the output is readable from the run.
1. Mint: workflow id `W`, node ids `SRC`, `N1`, port ids `SRC_OUT`, `N1_IN`, `N1_OUT`, connection id `C1`.
2. `POST /create-workflow` (8083):
```json
{
  "id": "W",
  "name": "Extract title",
  "source": {"repository": "<repo url or path>", "subpath": "workflows/W", "ref": "main"},
  "nodes": [
    { "id": "SRC", "name": "Work item", "position": {"x": 40, "y": 40},
      "inputs": [],
      "outputs": [ {"id": "SRC_OUT", "name": "work item", "schema": "object"} ],
      "definition": {"style": "work-item-input", "spec": {"inputSchema": "unknown"}} },
    { "id": "N1", "name": "Title", "position": {"x": 320, "y": 40},
      "inputs":  [ {"id": "N1_IN",  "name": "doc",  "schema": "object"} ],
      "outputs": [ {"id": "N1_OUT", "name": "title", "schema": "string"} ],
      "definition": {"style": "script", "spec": {"image": "orchestraion/node", "body": "export async function handler(runSpec) { const doc = runSpec.data.inputs.doc; return { outputs: { title: doc?.title ?? '' } }; }"}} }
  ],
  "connections": [ {"id": "C1", "outputPortId": "SRC_OUT", "inputPortId": "N1_IN"} ]
}
```
(Use real GUIDs — `"W"` here only for brevity.)
3. Publish: `QUERY /list-workflow-versions/W` → take the head `versionId`, then
   `POST /publish-workflow-version` `{ "id": "W", "versionId": "..." }` (with the owner's go-ahead).
4. Start: mint root id `R`, then `POST /create-attached-work-item` with
   `data: {"title": "..."}` (any object — default input type `unknown` allows all),
   then `POST /start-attached-workflow` with `workItemId: R`.
5. Poll `QUERY /list-work-items` (8080) with `{"metadata":{"rootWorkItemId": R}}`,
   read each item's tracked record (8081) until terminal, then
   `QUERY /get-work-item/{N1's work item id}` (8080) →
   `data.outputs.title` is the result.
## Not on the API yet — do not hunt for these
These are planned stories, not current endpoints. If a task seems to need
them, tell the owner instead of improvising:
- validate-only graph checking (save-as-validation is the only checker today)
- a single run-transcript query (poll the three reads above)
- try-a-single-node without running the whole workflow
- OpenAPI / a published machine-readable schema of these endpoints
- schedules — nothing in this authoring API starts a run except
  `create-attached-work-item` + `start-attached-workflow`. GitHub webhook
  rules on 8087 can start those same attached runs from a matching delivery.
## GitHub webhook rules
Point the repository webhook at `POST /hooks/github` on port 8087 and store the
shared secret as OrchestrAIon secret `github-webhook-secret`. A verified non-ping
delivery still wakes armed pull-request gates, and every matching webhook rule
starts its own attached run.

Configure rules on the orchestrator Webhooks page, or on 8087:
`POST /create-webhook-rule`, `POST /save-webhook-rule`, `POST /delete-webhook-rule`,
`QUERY /list-webhook-rules`, `QUERY /get-webhook-rule/{id}`.
```json
{
  "id": "<guid>",
  "event": "push",
  "owner": "acme",
  "repo": "widgets",
  "targetKind": "workflow",
  "workflowId": "<published workflow guid>",
  "data": { "title": "from-rule" },
  "payloadField": "payload"
}
```
- `event` is the GitHub event name, for example `push` or `pull_request`.
- `owner` and `repo` are optional filters. A rule with a repo filter does not
  match a delivery that has no repository.
- `actions` is an optional list of GitHub payload actions, for example
  `opened` and `synchronize`. An empty or omitted list matches every action.
  A non-empty list matches only a delivery whose `action` is in that list.
- `targetKind` is `workflow` or `delegate-workflow`.
- `data` is the static work-item object. Save rejects a `payloadField` that
  already exists on that object.
- On delivery, GitHub sets `data[payloadField]` to the verified payload and
  calls `create-attached-work-item` or `create-attached-delegate-work-item`
  with actor `github`. The work-item id is derived from the delivery id and
  the rule id, so a GitHub retry does not start a second run.
- The target workflow's input schema must allow that payload field. Update
  the schema separately; the rule UI does not change it.
## Standing etiquette
- `overwrite: true`, `publish-workflow-version`, and `delete-workflow` need the owner's explicit word.
- `actor` stays truthful: `"cursor"`, never a person's name.
- Reasons are one honest sentence about why the change or run exists.
- After authoring, GET the workflow back (`/get-workflow/{id}/head`) and diff your intent against it —
  the read-back is the only confirmation the server gives.
