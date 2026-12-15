import { access, constants } from "node:fs/promises";
import { execFile } from "node:child_process";
import path from "node:path";
import { promisify } from "node:util";

import { defineTool } from "@bifrost-ai/tools";

const execFileAsync = promisify(execFile);

const DEFAULT_INDEX_WAIT_MS = 120_000;
const INDEX_POLL_MS = 500;

export type CodegraphExploreArgs = {
  readonly query: string;
  readonly projectPath?: string;
  readonly maxFiles?: number;
};

export type RunCommandResult = {
  readonly stdout: string;
  readonly stderr: string;
  readonly exitCode: number;
};

export type RunCommand = (
  file: string,
  args: readonly string[],
) => Promise<RunCommandResult>;

export type CodegraphExploreDeps = {
  readonly workspaceRoot?: string;
  readonly runCommand?: RunCommand;
  readonly pathExists?: (target: string) => Promise<boolean>;
  readonly indexWaitMs?: number;
  readonly sleep?: (ms: number) => Promise<void>;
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
      typeof err.code === "number"
        ? err.code
        : Number.parseInt(String(err.code ?? "1"), 10) || 1;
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
  const fromEnv = process.env.BIFROST_WORKSPACE?.trim();
  const root = override?.trim() || fromEnv || process.cwd();
  return path.resolve(root);
};

const resolveProjectPath = (
  workspaceRoot: string,
  projectPath: string | undefined,
): string => {
  if (typeof projectPath === "string" && projectPath.trim()) {
    const candidate = path.isAbsolute(projectPath)
      ? path.resolve(projectPath)
      : path.resolve(workspaceRoot, projectPath);
    const relative = path.relative(workspaceRoot, candidate);
    if (relative.startsWith("..") || path.isAbsolute(relative)) {
      throw new Error("projectPath must resolve under BIFROST_WORKSPACE");
    }
    // Still accept projectPath for jail checks, but always index/explore the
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
  const result = await runCommand("codegraph", [
    "status",
    projectPath,
    "--json",
  ]);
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
    const init = await runCommand("codegraph", [
      "init",
      "-y",
      "--local-only",
      projectPath,
    ]);
    if (init.exitCode !== 0 && !init.stdout.trim()) {
      return `codegraph init failed:\n${init.stderr || init.stdout}`;
    }
  } else if ((statusBefore?.fileCount ?? 0) === 0) {
    // .codegraph exists but never produced files (e.g. explore raced ahead of indexing).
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

export const createCodegraphExplore = (deps: CodegraphExploreDeps = {}) => {
  const runCommand = deps.runCommand ?? defaultRunCommand;
  const pathExists = deps.pathExists ?? defaultPathExists;
  const workspaceOverride = deps.workspaceRoot;
  const indexWaitMs = deps.indexWaitMs ?? DEFAULT_INDEX_WAIT_MS;
  const sleep = deps.sleep ?? defaultSleep;

  const execute = async (args: CodegraphExploreArgs): Promise<string> => {
    const query = typeof args.query === "string" ? args.query.trim() : "";
    if (!query) {
      throw new Error("query is required");
    }

    const workspaceRoot = readWorkspaceRoot(workspaceOverride);
    const projectPath = resolveProjectPath(workspaceRoot, args.projectPath);

    const indexError = await ensureIndex(projectPath, pathExists, runCommand, {
      waitMs: indexWaitMs,
      sleep,
    });
    if (indexError) {
      return indexError;
    }

    const exploreArgs = ["explore", query, "--path", projectPath];
    if (
      typeof args.maxFiles === "number" &&
      Number.isFinite(args.maxFiles) &&
      args.maxFiles > 0
    ) {
      exploreArgs.push("--max-files", String(Math.floor(args.maxFiles)));
    }

    const result = await runCommand("codegraph", exploreArgs);
    const combined = [result.stdout.trim(), result.stderr.trim()]
      .filter((part) => part.length > 0)
      .join("\n");
    if (!combined) {
      return "codegraph explore returned no output";
    }
    if (!result.stdout.trim() && result.stderr.trim()) {
      return `codegraph explore failed:\n${result.stderr}`;
    }
    // Drop CLI "run another explore" footers — they push models into tool loops.
    return stripExplorationGuidance(combined);
  };

  return defineTool<CodegraphExploreArgs>({
    name: "codegraph_explore",
    description:
      "Browse a codebase via codegraph: returns relevant source and call paths for a query. Prefer one focused call; when the dump covers the flow you need, stop exploring and produce your final answer instead of calling this tool again.",
    parameters:
      "{ query: string; projectPath?: string; maxFiles?: number }",
    execute,
  });
};

export const codegraphExplore = createCodegraphExplore();
