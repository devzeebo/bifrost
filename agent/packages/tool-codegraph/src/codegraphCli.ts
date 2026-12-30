import { access, constants } from "node:fs/promises";
import { execFile } from "node:child_process";
import path from "node:path";
import { promisify } from "node:util";

const execFileAsync = promisify(execFile);

const DEFAULT_INDEX_WAIT_MS = 120_000;
const INDEX_POLL_MS = 500;

export type RunCommandResult = {
  readonly stdout: string;
  readonly stderr: string;
  readonly exitCode: number;
};

export type RunCommand = (file: string, args: readonly string[]) => Promise<RunCommandResult>;

export type CodegraphDeps = {
  readonly workspaceRoot?: string;
  readonly runCommand?: RunCommand;
  readonly pathExists?: (target: string) => Promise<boolean>;
  readonly indexWaitMs?: number;
  readonly sleep?: (ms: number) => Promise<void>;
};

export type CodegraphRunner = {
  /** Jail-check `projectPath`, ensure the index is ready, then run `codegraph <command> ...args --path <root>`. */
  readonly run: (command: string, args: readonly string[], projectPath?: string) => Promise<string>;
  /** Normalize a file argument to a path relative to the indexed workspace root. */
  readonly toProjectRelative: (filePath: string, label: string) => string;
  /** Record that workspace files changed so the next command runs `codegraph sync` first. */
  readonly markStale: () => void;
};

type CodegraphStatus = {
  readonly initialized?: boolean;
  readonly fileCount?: number;
  readonly index?: {
    readonly state?: string;
  };
  readonly rebuildInProgress?: boolean;
};

const defaultRunCommand: RunCommand = async (file, args) => {
  try {
    const { stdout, stderr } = await execFileAsync(file, [...args], {
      encoding: "utf8",
      maxBuffer: Number.MAX_SAFE_INTEGER,
      env: {
        ...process.env,
        CODEGRAPH_TELEMETRY: process.env.CODEGRAPH_TELEMETRY ?? "0",
      },
    });
    return { stdout: stdout ?? "", stderr: stderr ?? "", exitCode: 0 };
  } catch (error) {
    const err = error as {
      stdout?: string;
      stderr?: string;
      message?: string;
      code?: number | string;
    };
    const stderr =
      typeof err.stderr === "string" && err.stderr.trim()
        ? err.stderr
        : (err.message ?? String(error));
    const exitCode =
      typeof err.code === "number" ? err.code : Number.parseInt(String(err.code ?? "1"), 10) || 1;
    return {
      stdout: typeof err.stdout === "string" ? err.stdout : "",
      stderr,
      exitCode,
    };
  }
};

const defaultPathExists = async (target: string): Promise<boolean> => {
  try {
    await access(target, constants.F_OK);
    return true;
  } catch {
    return false;
  }
};

const defaultSleep = (ms: number) =>
  new Promise<void>((resolve) => {
    setTimeout(resolve, ms);
  });

const readWorkspaceRoot = (override?: string): string => {
  const fromEnv = process.env.ORCHESTRAION_WORKSPACE?.trim();
  const root = override?.trim() || fromEnv || process.cwd();
  return path.resolve(root);
};

const isUnder = (workspaceRoot: string, candidate: string): boolean => {
  const relative = path.relative(workspaceRoot, candidate);
  return !relative.startsWith("..") && !path.isAbsolute(relative);
};

const resolveProjectPath = (workspaceRoot: string, projectPath: string | undefined): string => {
  if (typeof projectPath === "string" && projectPath.trim()) {
    const candidate = path.isAbsolute(projectPath)
      ? path.resolve(projectPath)
      : path.resolve(workspaceRoot, projectPath);
    if (!isUnder(workspaceRoot, candidate)) {
      throw new Error("projectPath must resolve under ORCHESTRAION_WORKSPACE");
    }
    // Still accept projectPath for jail checks, but always index/query the
    // workspace root so subdirectory clones (e.g. ./repo) are scanned together.
  }

  return workspaceRoot;
};

const parseStatus = (stdout: string): CodegraphStatus | null => {
  const trimmed = stdout.trim();
  if (!trimmed) {
    return null;
  }
  try {
    return JSON.parse(trimmed) as CodegraphStatus;
  } catch {
    return null;
  }
};

const isIndexReady = (status: CodegraphStatus | null): boolean => {
  if (!status?.initialized) {
    return false;
  }
  const state = status.index?.state;
  if (state && state !== "complete") {
    return false;
  }
  if (status.rebuildInProgress) {
    return false;
  }
  return (status.fileCount ?? 0) > 0;
};

const readStatus = async (
  projectPath: string,
  runCommand: RunCommand,
): Promise<CodegraphStatus | null> => {
  const result = await runCommand("codegraph", ["status", projectPath, "--json"]);
  return parseStatus(result.stdout) ?? parseStatus(result.stderr);
};

const waitForIndexReady = async (
  projectPath: string,
  runCommand: RunCommand,
  options: {
    readonly waitMs: number;
    readonly sleep: (ms: number) => Promise<void>;
  },
): Promise<CodegraphStatus | null> => {
  const deadline = Date.now() + options.waitMs;
  let last: CodegraphStatus | null = null;
  while (Date.now() <= deadline) {
    last = await readStatus(projectPath, runCommand);
    if (isIndexReady(last)) {
      return last;
    }
    await options.sleep(INDEX_POLL_MS);
  }
  return last;
};

const ensureIndex = async (
  projectPath: string,
  pathExists: (target: string) => Promise<boolean>,
  runCommand: RunCommand,
  options: {
    readonly waitMs: number;
    readonly sleep: (ms: number) => Promise<void>;
  },
): Promise<string | null> => {
  const indexDir = path.join(projectPath, ".codegraph");
  const existing = await pathExists(indexDir);
  const statusBefore = existing ? await readStatus(projectPath, runCommand) : null;
  if (isIndexReady(statusBefore)) {
    return null;
  }

  if (!existing) {
    const init = await runCommand("codegraph", ["init", "-y", "--local-only", projectPath]);
    if (init.exitCode !== 0 && !init.stdout.trim()) {
      return `codegraph init failed:\n${init.stderr || init.stdout}`;
    }
  } else if ((statusBefore?.fileCount ?? 0) === 0) {
    // .codegraph exists but never produced files (e.g. a query raced ahead of indexing).
    const rebuild = await runCommand("codegraph", ["index", projectPath]);
    if (rebuild.exitCode !== 0 && !rebuild.stdout.trim()) {
      return `codegraph index failed:\n${rebuild.stderr || rebuild.stdout}`;
    }
  }

  const ready = await waitForIndexReady(projectPath, runCommand, options);
  if (!isIndexReady(ready)) {
    const detail = ready ? JSON.stringify(ready) : "no status";
    return `codegraph index not ready after ${options.waitMs}ms: ${detail}`;
  }
  return null;
};

const stripExplorationGuidance = (text: string): string => {
  const marker = /\n(?:>\s*)?\*\*Exploration guidance\b/i;
  const match = marker.exec(text);
  if (match === null || match.index === undefined) {
    return text;
  }
  return text.slice(0, match.index).trimEnd();
};

export const createCodegraphRunner = (deps: CodegraphDeps = {}): CodegraphRunner => {
  const runCommand = deps.runCommand ?? defaultRunCommand;
  const pathExists = deps.pathExists ?? defaultPathExists;
  const workspaceOverride = deps.workspaceRoot;
  const indexWaitMs = deps.indexWaitMs ?? DEFAULT_INDEX_WAIT_MS;
  const sleep = deps.sleep ?? defaultSleep;

  // Parallel tool calls in one model turn share a single index check so they
  // cannot race init/index on a half-built database.
  const pendingIndex = new Map<string, Promise<string | null>>();
  const ensureIndexOnce = (projectPath: string): Promise<string | null> => {
    const pending = pendingIndex.get(projectPath);
    if (pending !== undefined) {
      return pending;
    }
    const started = ensureIndex(projectPath, pathExists, runCommand, {
      waitMs: indexWaitMs,
      sleep,
    }).finally(() => {
      pendingIndex.delete(projectPath);
    });
    pendingIndex.set(projectPath, started);
    return started;
  };

  // Writes bump staleGeneration; commands sync until syncedGeneration catches up.
  // Concurrent commands share the in-flight sync.
  let staleGeneration = 0;
  let syncedGeneration = 0;
  let pendingSync: Promise<string | null> | undefined;
  const syncOnce = (projectPath: string): Promise<string | null> => {
    if (pendingSync !== undefined) {
      return pendingSync;
    }
    const target = staleGeneration;
    pendingSync = runCommand("codegraph", ["sync", projectPath])
      .then((result) => {
        syncedGeneration = Math.max(syncedGeneration, target);
        return result.exitCode !== 0 && !result.stdout.trim()
          ? `codegraph sync failed:\n${result.stderr || result.stdout}`
          : null;
      })
      .finally(() => {
        pendingSync = undefined;
      });
    return pendingSync;
  };
  const syncIfStale = async (projectPath: string): Promise<string | null> => {
    while (syncedGeneration < staleGeneration) {
      const syncError = await syncOnce(projectPath);
      if (syncError !== null) {
        return syncError;
      }
    }
    return null;
  };

  const markStale = () => {
    staleGeneration += 1;
  };

  const run = async (
    command: string,
    args: readonly string[],
    projectPath?: string,
  ): Promise<string> => {
    const workspaceRoot = readWorkspaceRoot(workspaceOverride);
    const root = resolveProjectPath(workspaceRoot, projectPath);

    const indexError = await ensureIndexOnce(root);
    if (indexError) {
      return indexError;
    }
    const syncError = await syncIfStale(root);
    const output = await runCodegraph(command, args, root);
    return syncError === null
      ? output
      : `${syncError}\nResults below may not reflect recent writes.\n\n${output}`;
  };

  const runCodegraph = async (
    command: string,
    args: readonly string[],
    root: string,
  ): Promise<string> => {
    const result = await runCommand("codegraph", [command, ...args, "--path", root]);
    const combined = [result.stdout.trim(), result.stderr.trim()]
      .filter((part) => part.length > 0)
      .join("\n");
    if (!combined) {
      return `codegraph ${command} returned no output`;
    }
    if (!result.stdout.trim() && result.stderr.trim()) {
      return `codegraph ${command} failed:\n${result.stderr}`;
    }
    // Drop CLI "run another explore" footers — they push models into tool loops.
    return stripExplorationGuidance(combined);
  };

  const toProjectRelative = (filePath: string, label: string): string => {
    const trimmed = filePath.trim();
    if (!trimmed) {
      throw new Error(`${label} is required`);
    }
    const workspaceRoot = readWorkspaceRoot(workspaceOverride);
    const candidate = path.isAbsolute(trimmed)
      ? path.resolve(trimmed)
      : path.resolve(workspaceRoot, trimmed);
    if (!isUnder(workspaceRoot, candidate)) {
      throw new Error(`${label} must resolve under ORCHESTRAION_WORKSPACE`);
    }
    return path.relative(workspaceRoot, candidate).split(path.sep).join("/");
  };

  return { run, toProjectRelative, markStale };
};
