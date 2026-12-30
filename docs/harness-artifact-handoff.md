# Harness artifact handoff (unique contexts)

## Goal

Make the OrchestrAIon harness a **capable runtime with custom tools** where:

- End users own skills/prompts and tool wiring.
- **Each harness execution is a unique context** (fresh transcript).
- Nodes pass work via **intentional artifacts** that become the next node’s **inputs**.
- Tool outputs (including codegraph) stay **full-fidelity within a run** — no truncation.

## Hard rules

- **Do not** forward raw transcripts, reasoning, or `function_call*` history across nodes (context pollution: foreign tools, secret instructions, unintended skill leakage).
- **Do** allow artifacts produced by one harness (port values from `outputs.json`, workspace files written on purpose) to be mapped as inputs into the next harness.
- A shared workspace is an author-owned handoff surface. The harness is not told about other runs in that folder.
- **Do not** bake coding-agent policy into the harness (“trust the plan”, “don’t explore”). That belongs only in user skills if authors want it.
- **Do not** stuff prior dumps into `instructions`; skills remain author-owned.

## Allowed vs forbidden handoff

```mermaid
flowchart LR
  producer[Producer_unique_context]
  artifacts[Intentional_artifacts]
  ports[Workflow_port_inputs]
  consumer[Consumer_unique_context]

  producer -->|"outputs.json / workspace files"| artifacts
  artifacts -->|"advance maps to inputs"| ports
  ports -->|"input assembly → first user turn"| consumer
```

**Allowed**

- Workflow port values from the producer’s `outputs.json`.
- Shared-workspace files the producer deliberately wrote, referenced by those inputs.
- Receiving node’s own skill text describing how to use its inputs/tools.

**Forbidden**

- Copying upstream transcript JSONL into the next run-spec or model `input`.
- Seeding prior tool calls/results or reasoning into the consumer session.
- Implicit “include upstream session” behavior.

## Feature work

### 1. Input assembly from artifacts

Today [`docker/run-harness.mjs`](../docker/run-harness.mjs) `buildPrompt()` often JSON-wraps nested shapes like `{ prompt: { result: "…" } }` into one opaque user message.

Improve assembly so declared inputs become a clear initial user turn (named ports, JSDoc descriptions, prose vs structured values) **without** injecting any prior transcript. Still one unique context — just a better first message from intentional inputs.

### 2. Documented port types + structured outputs

Harness input/output port TypeScript schemas **must** include JSDoc (`/** … */`) explaining each value. Outputs must be strict concrete types. The harness turn loop passes the composed output object as Responses API `text.format` `json_schema` (strict) so a completing turn is guaranteed to match the ports and write valid `outputs.json`.

### 3. Author ergonomics for handoff artifacts

Help producers emit useful handoffs without harness policy:

- Structured `outputs.json` aligned to output ports (paths, decisions, checklists — whatever the workflow schema asks for).
- Optional workspace files as first-class artifacts when the port value points at them.
- Docs/examples for “artifact on a port,” not “forward the session.”

### 4. Enforce transcript isolation

Confirm and keep the boundary:

- Per-run transcripts under ephemeral output stay observational (and for that run’s model loop only).
- Shared-workspace files must not be treated as session memory; only deliberate files survive as artifacts. Starting a later node on a shared workspace does not delete files there.
- No worker/advance path may attach upstream `execution.transcript` into a downstream harness prompt or seed.

### 5. Tools within a run

Leave tool-codegraph (and other tools) **uncapped** inside a single harness. Context pressure is an author concern (what artifacts and skills say, `maxTurns`, wall-clock) — not silent truncation or cross-node history replay.

## Out of scope

- Raising `ExecutionTimeout` as the primary fix.
- Hardcoded implement/plan agent personas in the harness.
- Provider `store` / `previous_response_id` continuation across nodes.
- Exposing lighter codegraph CLI modes unless needed after artifact/input-assembly work.

## Implementation checklist

- [x] Improve run-harness port → initial user message assembly from intentional inputs (JSDoc + named ports; no nested JSON noise)
- [x] Documented harness I/O types + composed `text.format` json_schema so completing turns write structured `outputs.json`
- [ ] Document/ergonomics for producing workspace file artifacts authors can put on ports
- [x] Keep per-node transcripts isolated; ensure no path forwards transcript/tool history into downstream run-specs or model input
