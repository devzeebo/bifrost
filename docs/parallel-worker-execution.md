# Parallel worker execution

## Story

As a workflow author, I can run more than one harness or script on a worker at the same time, including nodes that share a local workspace folder. I own that folder: I choose the path, write the files, and coordinate any concurrent use. The platform keeps each run's cleanroom input and output separate, and the harness is not told that other runs may be using the same folder.

## Why this is blocked today

A worker can already claim many work items, but execution is serialized twice:

- [`net/Domains/Orchestraion.WorkerNode/WorkerNodeWolverine.cs`](../net/Domains/Orchestraion.WorkerNode/WorkerNodeWolverine.cs) puts `ExecuteHarness` on a `Sequential()` local queue.
- [`net/Domains/Orchestraion.WorkerNode/HarnessExecutionSlot.cs`](../net/Domains/Orchestraion.WorkerNode/HarnessExecutionSlot.cs) is a `SemaphoreSlim(1,1)` acquired at the start of [`ExecuteHarnessHandler.Handle`](../net/Domains/Orchestraion.WorkerNode/ExecuteHarness.cs).

That lock is worker-wide. Unrelated runs with private folders wait too. Fan-out such as the seven PR-review harnesses is drafted together and then executed one node at a time.

The serial gate also hides platform files that currently live on the workspace bind:

- Scripts write `run-spec.json` and `body.mjs` and read `outputs.json` from `/workspace` via [`docker/run-script.mjs`](../docker/run-script.mjs).
- Script skills are placed on the workspace (`primary/`, `skills/`).
- [`HarnessProcessRunner`](../net/Domains/Orchestraion.WorkerNode/HarnessProcessRunner.cs) creates `stdout.log` and `stderr.log` in the process working directory, which [`ExecuteHarness`](../net/Domains/Orchestraion.WorkerNode/ExecuteHarness.cs) currently sets to the workspace. Live tailing in [`ExecutionLogBroker`](../net/Domains/Orchestraion.WorkerNode/ExecutionLogBroker.cs) reads those workspace paths.
- [`EnsureSharedWorkspace`](../net/Domains/Orchestraion.WorkerNode/ExecuteHarness.cs) deletes `outputs.json`, `body.mjs`, `primary/`, and `skills/` on the shared folder before each node.

Harness nodes already stage cleanroom I/O in per-run temp dirs mounted at `/agent/input` and `/agent/output`. Scripts do not.

```mermaid
flowchart LR
  subgraph today [Today]
    claimAll[Dispatch claims all pending]
    serial[One ExecuteHarness at a time]
    sharedIo[Script I/O and logs on workspace]
    claimAll --> serial --> sharedIo
  end
  subgraph next [After]
    claimAll2[Dispatch claims all pending]
    parallel[Claimed runs execute concurrently]
    workspaceBind["Workspace bind may be shared"]
    cleanroom["Per-run /agent/input and /agent/output"]
    claimAll2 --> parallel
    parallel --> workspaceBind
    parallel --> cleanroom
  end
```

## Decisions

- Remove both serial gates. Do not add a workspace lock, a shared-folder semaphore, or a harness/script message about other occupants.
- Leave orchestrator dispatch and `IsAvailable` as they are. Dispatch already claims every pending item onto online workers; claiming is not the bottleneck.
- After dropping `Sequential()`, do not inherit Wolverine's default local-queue cap of `max(processor count, 5)`. Set the `ExecuteHarness` queue so every claimed job on that worker can run. Host CPU and memory are the remaining limit. No new max-parallel product setting.
- The local workspace filesystem may be shared. Correct folder layout, file names, and concurrent writes are the author's responsibility.
- Cleanroom input and output are per run, always, for harness and script nodes.
- Process `stdout.log` / `stderr.log` are per run and live with that run's cleanroom output, not on the author workspace.
- Script SSH config is platform scratch. Write it on that run's input staging and mount it from there, so two script runs on one workspace do not rewrite the same config file.
- Stop platform cleanup of the shared workspace. Do not delete author files because a later node started.
- Container names stay per run (`orchestraion-run-{runId}`). Kill/cancel stays per run via [`HarnessRunGate`](../net/Domains/Orchestraion.WorkerNode/HarnessRunGate.cs).

## Target layout

Workspace bind stays `hostWorkspace:/workspace` with `ORCHESTRAION_WORKSPACE=/workspace` and `-w /workspace`.

Each harness and script run gets:

- Host temp input, mounted read-only at `/agent/input`, holding `run-spec.json`, `body.mjs` for scripts, `primary/`, and `skills/`.
- Host temp output, mounted at `/agent/output`, holding `outputs.json`, transcripts, `stdout.log`, and `stderr.log`.
- Env `ORCHESTRAION_INPUT=/agent/input` and `ORCHESTRAION_OUTPUT=/agent/output`.

[`docker/run-script.mjs`](../docker/run-script.mjs) reads the spec and body from `ORCHESTRAION_INPUT` and writes `outputs.json` to `ORCHESTRAION_OUTPUT`. The handler still receives the run spec and still uses `/workspace` for author files. [`docker/run-harness.mjs`](../docker/run-harness.mjs) already uses that cleanroom layout.

`ReportOutcome` reads script outputs from the run's output staging, the same way harness runs already do. Script transcripts are looked up under that output root.

## Implementation

### Remove the serial restriction

- Delete [`HarnessExecutionSlot.cs`](../net/Domains/Orchestraion.WorkerNode/HarnessExecutionSlot.cs) and its registration in [`Program.cs`](../net/Domains/Orchestraion.WorkerNode/Program.cs).
- Drop the slot parameter and `Acquire` from [`ExecuteHarnessHandler`](../net/Domains/Orchestraion.WorkerNode/ExecuteHarness.cs).
- In [`WorkerNodeWolverine.cs`](../net/Domains/Orchestraion.WorkerNode/WorkerNodeWolverine.cs), replace `LocalQueueFor<ExecuteHarness>().Sequential()` with a parallel queue whose `MaximumParallelMessages` is high enough that claimed jobs are not re-serialized. Keep the durable local queue policy already applied to worker queues.
- Update the generated static handler [`ExecuteHarnessHandler468362748.cs`](../net/Domains/Orchestraion.WorkerNode/Internal/Generated/WolverineHandlers/ExecuteHarnessHandler468362748.cs) to match the new `Handle` signature. WorkerNode uses `TypeLoadMode.Static`.
- Update the comment in [`ExecuteClaimedWork.cs`](../net/Domains/Orchestraion.WorkerNode/ExecuteClaimedWork.cs) that says harness execution is enqueued serially.
- Update the drain comment in [`HarnessProcessRunner.cs`](../net/Domains/Orchestraion.WorkerNode/HarnessProcessRunner.cs) that refers to releasing the serial slot.

### Make cleanroom I/O per run for scripts and harnesses

In [`ExecuteHarness.cs`](../net/Domains/Orchestraion.WorkerNode/ExecuteHarness.cs):

- Create input and output staging for both styles.
- Write script `run-spec.json`, `body.mjs`, and skills into the input staging directory.
- Mount `/agent/input:ro` and `/agent/output` on script containers as well as harness containers. [`BuildHarnessContainerArgs`](../net/Domains/Orchestraion.WorkerNode/ExecuteHarness.cs) can become the shared cleanroom mount helper, or scripts can reuse the same mount/env additions.
- Set `artifactRoot` to the output staging directory for both styles.
- Pass the output staging directory, not the workspace, as the process working directory so `stdout.log` and `stderr.log` are per run.
- Point [`ExecutionLogBroker.RegisterRun`](../net/Domains/Orchestraion.WorkerNode/ExecutionLogBroker.cs) at those per-run log paths. Transcript tailing already uses `artifactRoot/transcripts`.
- Change `EnsureSharedWorkspace` so it only creates the directory. Remove the artifact deletes.
- Move script SSH config off `workspace/.orchestraion/ssh/config` onto the run's input staging path, and mount that host path at `/root/.ssh/config`.

In [`docker/run-script.mjs`](../docker/run-script.mjs), resolve spec, body, and outputs from `ORCHESTRAION_INPUT` / `ORCHESTRAION_OUTPUT`, with the same `/agent/input` and `/agent/output` defaults as the harness.

Rebuild `orchestraion/node` (and therefore `orchestraion/node-gh`) so script containers pick up the runner change. The worker image still does not ship Node.

### Tests

Update [`net/Tests/Orchestraion.Tests/WorkerNode/ExecuteHarnessTests.cs`](../net/Tests/Orchestraion.Tests/WorkerNode/ExecuteHarnessTests.cs):

- Replace `serial_slot_runs_second_job_after_first` with a test that two handlers overlap: the second run starts before the first is released.
- Script assertions read `body.mjs` from the `/agent/input` volume, not `LastWorkingDirectory`.
- Shared-workspace coverage keeps the author file (`repo/README.md`) and no longer expects the worker to delete a workspace `outputs.json`.
- Script success writes and reads `outputs.json` from `/agent/output`.
- SSH config is asserted on the input staging mount, not under the workspace.
- Two overlapping runs that share a workspace get distinct input, output, and log paths.

[`HarnessProcessRunnerTests`](../net/Tests/Orchestraion.Tests/WorkerNode/HarnessProcessRunnerTests.cs) and [`ExecutionLogBrokerTests`](../net/Tests/Orchestraion.Tests/WorkerNode/ExecutionLogBrokerTests.cs) keep covering log files; point them at the per-run output directory where the handler now registers paths.

Run `dotnet test` for the worker execution tests after the handler signature change.

### Author-facing docs

- [`.agents/skills/orchestraion-workflow-edit/SKILL.md`](../.agents/skills/orchestraion-workflow-edit/SKILL.md): the worker stages the script body on the run's cleanroom input. The workspace folder is the author's. Shared folders are allowed; the author coordinates concurrent use.
- [`CONTRIBUTING.md`](../CONTRIBUTING.md): smoke scripts must not treat workspace-root `outputs.json` as the node result. Harness cleanroom output is already off the workspace; scripts join that layout. Retained review artifacts are the workspace tree plus the run record, not workspace-root I/O files.
- [`docs/harness-artifact-handoff.md`](harness-artifact-handoff.md): a shared workspace is an author-owned handoff surface. The harness is not informed of other runs in that folder.
- Update [`scripts/run-script-node.mjs`](../scripts/run-script-node.mjs) and [`scripts/run-harness-node.mjs`](../scripts/run-harness-node.mjs) to print success from the work item / run outcome rather than scanning workspace-root `outputs.json` or `run-spec.json`.

## Acceptance

- Two claimed harness or script work items on one worker can be inside `docker run` at the same time.
- Nodes that share `metadata.workspace` mount the same host folder and do not wait on each other.
- Each run's `run-spec.json`, script body, skills, `outputs.json`, transcripts, and stdio logs are isolated from every other run.
- Starting a later node on a shared workspace does not delete files in that folder.
- The harness prompt, skills, and environment do not mention concurrent occupants.
- A script or harness can still read and write author files under `/workspace`. If two concurrent nodes fight over those files, that failure belongs to the workflow.
- Cancel still kills only the named `orchestraion-run-{runId}` container.

## Out of scope

- Orchestrator placement, worker capacity, and `IsAvailable`.
- Platform coordination of shared git checkouts, codegraph indexes, or author file locks.
- Deleting leftover `/tmp/orchestraion-{input,output}-*` staging directories after a run.
- Changing workflow graphs, including the PR review workflow.
