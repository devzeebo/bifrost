<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="logo-dark.webp" />
    <source media="(prefers-color-scheme: light)" srcset="logo.webp" />
    <img src="logo.webp" alt="OrchestrAIon" width="280" />
  </picture>
</p>

# OrchestrAIon

OrchestrAIon runs agent and script workflows as graphs of work items. A workflow is a versioned node graph stored in git. Publishing a version makes it runnable. Starting a run creates a root work item, drafts node work onto workers, and records outputs on the ledger.

The orchestrator UI is the operator surface for cluster status, work items, workflows, delegate workflows, projects, secrets, skills, webhooks, and usage.

## What it does

- **Workflows** are graphs of `work-item-input`, `harness`, `script`, `gate`, and `retry` nodes. Definitions live in a git repository as YAML directories. Each save is a commit; only a published version runs.
- **Delegate workflows** chain published workflows with `execute-workflow`, waiting `gate`, and `output` nodes. Routing can follow a single connection or an LLM choice among several.
- **Work items** are the ledger. The orchestrator tracks execution, claims work for worker nodes, and records success or failure.
- **Workers** run harness and script nodes in `orchestraion/node` (or `orchestraion/node-gh` when a script needs the GitHub CLI). Gate and retry nodes run in the workflows process.
- **Projects** register repositories and link them to projects. A workflow source can name a registered repository.
- **Secrets** store global and project-scoped values. HTTP never returns a secret value. Scripts read a secret through `/opt/orchestraion/secrets.mjs`.
- **Skills** are the capability workshop: asks, criteria, evals, and published skill text.
- **GitHub** verifies `POST /hooks/github`, wakes armed pull-request gates, and starts attached runs from webhook rules.

Reads use the HTTP `QUERY` method with a JSON body. Commands use `POST`. There is no authentication on the local stack.

## Quick start

Prerequisites:

- Docker with the Sysbox runtime (`sysbox-runc`)
- `pnpm`
- `smee` (`smee-client`) for local GitHub webhook forwarding
- Bash with `wait -n` and `setsid`

On Arch, install and enable Sysbox, register `sysbox-runc` in `/etc/docker/daemon.json`, and restart Docker. `./dev` stops if the runtime or the `sysbox` service is missing.

```bash
cp orchestraion-server/.env.example orchestraion-server/.env
# Set ORCHESTRAION_WORKSPACES_HOST_PATH to an absolute host directory.
./dev
```

`./dev` builds the node images, starts the compose stack, loads `orchestraion/node` and `orchestraion/node-gh` into the worker's inner Docker daemon, serves the UI, and forwards `https://smee.zeebo.dev/yIitQR1cTRC0a8E-` to the local GitHub hook.

| Surface | URL |
|---------|-----|
| Orchestrator UI | http://127.0.0.1:5174 |
| Work items API | http://127.0.0.1:8080 |
| Orchestrator API | http://127.0.0.1:8081 |
| Skills API | http://127.0.0.1:8082 |
| Workflows API | http://127.0.0.1:8083 |
| Projects API | http://127.0.0.1:8084 |
| Secrets API | http://127.0.0.1:8085 |
| Delegate workflows API | http://127.0.0.1:8086 |
| GitHub hook | http://127.0.0.1:8087 |
| Smee webhook | https://smee.zeebo.dev/yIitQR1cTRC0a8E- |
| RabbitMQ management | http://127.0.0.1:15672 (`orchestraion` / `orchestraion`) |

Postgres and RabbitMQ use user, password, and database `orchestraion`.

Harness nodes default to `ORCHESTRAION_HARNESS_MODE=passthrough`, which lets a node exit successfully without a model call. Set `ORCHESTRAION_HARNESS_MODE=agent` and `ORCHESTRAION_AI_API_KEY` for a real run.

## Repository layout

| Path | Role |
|------|------|
| `net/Domains/` | Bounded contexts: work items, orchestrator, workflows, delegate workflows, projects, secrets, skills, GitHub, worker node |
| `net/Infrastructure/` | Bus, RPC, configuration, type schema, AI client, git provider plugins |
| `net/Tests/Orchestraion.Tests` | Backend tests |
| `web/orchestrator` | Orchestrator UI |
| `agent/` | Harness, engines, and tools baked into `orchestraion/node` |
| `orchestraion-server/` | Compose stack, config, and solution |
| `docker/` | Cleanroom base and node workload images |
| `docs/` | RPC, aggregate roots, and other design notes |
| `CONTRIBUTING.md` | Build, test, topology, and domain conventions |

## Build and test

```bash
dotnet build orchestraion-server/orchestraion-server.slnx
dotnet test orchestraion-server/orchestraion-server.slnx
```

Integration tests start a Postgres container, so Docker must be available.

Orchestrator UI:

```bash
cd web/orchestrator
pnpm install
pnpm test
```

Agent packages need Node 22 and npm 12.2.1:

```bash
cd agent
npm ci
npm run ready
```

## Further reading

- [CONTRIBUTING.md](CONTRIBUTING.md) — layout, Sysbox, smoke scripts, and pull-request rules
- [docs/ddd-aggregate-roots.md](docs/ddd-aggregate-roots.md) — aggregate folders, commands, and events
- [docs/rpc.md](docs/rpc.md) — JSON-RPC over the Unix socket
- [agent/README.md](agent/README.md) — harness CLI and packages
- [.agents/skills/orchestraion-workflow-edit/SKILL.md](.agents/skills/orchestraion-workflow-edit/SKILL.md) — workflow and delegate-workflow HTTP authoring
