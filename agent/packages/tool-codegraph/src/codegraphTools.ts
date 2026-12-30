import { defineTool, type Tool } from "@orchestraion/tools";

import { createCodegraphRunner, type CodegraphDeps, type CodegraphRunner } from "./codegraphCli.ts";
import { createCodegraphExploreWithRunner } from "./codegraphExplore.ts";

export type CodegraphQueryArgs = {
  readonly search: string;
  readonly limit?: number;
  readonly kind?: string;
  readonly projectPath?: string;
};

export type CodegraphNodeArgs = {
  readonly name?: string;
  readonly file?: string;
  readonly offset?: number;
  readonly limit?: number;
  readonly symbolsOnly?: boolean;
  readonly projectPath?: string;
};

export type CodegraphFilesFormat = "tree" | "flat" | "grouped" | "package";

export type CodegraphFilesArgs = {
  readonly filter?: string;
  readonly pattern?: string;
  readonly tests?: boolean;
  readonly format?: CodegraphFilesFormat;
  readonly maxDepth?: number;
  readonly projectPath?: string;
};

export type CodegraphCallGraphArgs = {
  readonly symbol: string;
  readonly file?: string;
  readonly limit?: number;
  readonly projectPath?: string;
};

export type CodegraphImpactArgs = {
  readonly symbol: string;
  readonly file?: string;
  readonly depth?: number;
  readonly projectPath?: string;
};

export type CodegraphAffectedArgs = {
  readonly files: readonly string[];
  readonly depth?: number;
  readonly filter?: string;
  readonly projectPath?: string;
};

const PROJECT_PATH_DOC =
  "/** Optional path under the workspace (jail check only; the whole workspace is always indexed). */";

const FILES_FORMATS: readonly CodegraphFilesFormat[] = ["tree", "flat", "grouped", "package"];

const requireText = (value: unknown, label: string): string => {
  const text = typeof value === "string" ? value.trim() : "";
  if (!text) {
    throw new Error(`${label} is required`);
  }
  return text;
};

const optionalText = (value: unknown): string | undefined => {
  const text = typeof value === "string" ? value.trim() : "";
  return text ? text : undefined;
};

const optionalPositiveInt = (value: unknown, label: string): number | undefined => {
  if (value === undefined || value === null) {
    return undefined;
  }
  if (typeof value !== "number" || !Number.isFinite(value) || value < 1) {
    throw new Error(`${label} must be a positive integer`);
  }
  return Math.floor(value);
};

const pushOption = (args: string[], flag: string, value: string | number | undefined) => {
  if (value !== undefined) {
    args.push(flag, String(value));
  }
};

const optionalFile = (
  runner: CodegraphRunner,
  value: unknown,
  label: string,
): string | undefined => {
  const text = optionalText(value);
  return text === undefined ? undefined : runner.toProjectRelative(text, label);
};

export const createCodegraphQuery = (runner: CodegraphRunner) =>
  defineTool<CodegraphQueryArgs>({
    name: "codegraph_query",
    description:
      "Find symbols by name via the codegraph index (fuzzy match). Returns a compact list of matching functions/classes/types with file:line locations. Use this to locate a definition before reading it with codegraph_node.",
    parameters: `{
  /** Symbol name or partial name to search for. */
  search: string;
  /** Maximum results (default 10). */
  limit?: number;
  /** Filter by node kind, e.g. function, method, class, interface, type, variable, component. */
  kind?: string;
  ${PROJECT_PATH_DOC}
  projectPath?: string;
}`,
    execute: async (args) => {
      const search = requireText(args.search, "search");
      const cliArgs = [search];
      pushOption(cliArgs, "--limit", optionalPositiveInt(args.limit, "limit"));
      pushOption(cliArgs, "--kind", optionalText(args.kind));
      return runner.run("query", cliArgs, args.projectPath);
    },
  });

export const createCodegraphNode = (runner: CodegraphRunner) =>
  defineTool<CodegraphNodeArgs>({
    name: "codegraph_node",
    description:
      "Read code via codegraph. With `name`: one symbol's source plus its caller/callee trail. With `file`: the file's current on-disk contents with line numbers plus its dependents (use offset/limit to page, symbolsOnly for just the symbol map).",
    parameters: `{
  /** Symbol name to show. Combine with file to disambiguate. */
  name?: string;
  /** File path (relative to the workspace, e.g. repo/src/index.ts). Without name, reads the file. */
  file?: string;
  /** File mode: 1-based start line. */
  offset?: number;
  /** File mode: maximum number of lines. */
  limit?: number;
  /** File mode: return only the symbol map and dependents. */
  symbolsOnly?: boolean;
  ${PROJECT_PATH_DOC}
  projectPath?: string;
}`,
    execute: async (args) => {
      const name = optionalText(args.name);
      const file = optionalFile(runner, args.file, "file");
      if (name === undefined && file === undefined) {
        throw new Error("name or file is required");
      }
      const cliArgs = name === undefined ? [] : [name];
      pushOption(cliArgs, "--file", file);
      pushOption(cliArgs, "--offset", optionalPositiveInt(args.offset, "offset"));
      pushOption(cliArgs, "--limit", optionalPositiveInt(args.limit, "limit"));
      if (args.symbolsOnly === true) {
        cliArgs.push("--symbols-only");
      }
      return runner.run("node", cliArgs, args.projectPath);
    },
  });

export const createCodegraphFiles = (runner: CodegraphRunner) =>
  defineTool<CodegraphFilesArgs>({
    name: "codegraph_files",
    description:
      "List indexed project files via codegraph, optionally scoped to a directory or glob. Use this instead of guessing paths.",
    parameters: `{
  /** Only files under this directory (relative to the workspace, e.g. repo/web/src). */
  filter?: string;
  /** Glob the file names must match, e.g. *.spec.tsx. */
  pattern?: string;
  /** true: only test files; false: exclude test files; omit: all files. */
  tests?: boolean;
  /** Output format (default tree). */
  format?: "tree" | "flat" | "grouped" | "package";
  /** Maximum directory depth for tree format. */
  maxDepth?: number;
  ${PROJECT_PATH_DOC}
  projectPath?: string;
}`,
    execute: async (args) => {
      const cliArgs: string[] = [];
      pushOption(cliArgs, "--filter", optionalFile(runner, args.filter, "filter"));
      pushOption(cliArgs, "--pattern", optionalText(args.pattern));
      if (args.tests === true) {
        cliArgs.push("--tests");
      } else if (args.tests === false) {
        cliArgs.push("--no-tests");
      }
      const format = optionalText(args.format);
      if (format !== undefined) {
        if (!FILES_FORMATS.includes(format as CodegraphFilesFormat)) {
          throw new Error(`format must be one of ${FILES_FORMATS.join(", ")}`);
        }
        cliArgs.push("--format", format);
      }
      pushOption(cliArgs, "--max-depth", optionalPositiveInt(args.maxDepth, "maxDepth"));
      return runner.run("files", cliArgs, args.projectPath);
    },
  });

const createCallGraphTool = (
  runner: CodegraphRunner,
  command: "callers" | "callees",
  description: string,
) =>
  defineTool<CodegraphCallGraphArgs>({
    name: `codegraph_${command}`,
    description,
    parameters: `{
  /** Symbol name. */
  symbol: string;
  /** Narrow to definitions in this file (path or suffix). */
  file?: string;
  /** Maximum results per definition (default 20). */
  limit?: number;
  ${PROJECT_PATH_DOC}
  projectPath?: string;
}`,
    execute: async (args) => {
      const symbol = requireText(args.symbol, "symbol");
      const cliArgs = [symbol];
      pushOption(cliArgs, "--file", optionalText(args.file));
      pushOption(cliArgs, "--limit", optionalPositiveInt(args.limit, "limit"));
      return runner.run(command, cliArgs, args.projectPath);
    },
  });

export const createCodegraphCallers = (runner: CodegraphRunner) =>
  createCallGraphTool(
    runner,
    "callers",
    "List the functions/methods/components that call or reference a symbol, with file:line locations. Use this to find where to wire a change in.",
  );

export const createCodegraphCallees = (runner: CodegraphRunner) =>
  createCallGraphTool(
    runner,
    "callees",
    "List the functions/methods/components a symbol calls, with file:line locations.",
  );

export const createCodegraphImpact = (runner: CodegraphRunner) =>
  defineTool<CodegraphImpactArgs>({
    name: "codegraph_impact",
    description:
      "Show the code transitively affected by changing a symbol (its blast radius), grouped by file.",
    parameters: `{
  /** Symbol name. */
  symbol: string;
  /** Narrow to definitions in this file (path or suffix). */
  file?: string;
  /** Traversal depth (default 2). */
  depth?: number;
  ${PROJECT_PATH_DOC}
  projectPath?: string;
}`,
    execute: async (args) => {
      const symbol = requireText(args.symbol, "symbol");
      const cliArgs = [symbol];
      pushOption(cliArgs, "--file", optionalText(args.file));
      pushOption(cliArgs, "--depth", optionalPositiveInt(args.depth, "depth"));
      return runner.run("impact", cliArgs, args.projectPath);
    },
  });

export const createCodegraphAffected = (runner: CodegraphRunner) =>
  defineTool<CodegraphAffectedArgs>({
    name: "codegraph_affected",
    description:
      "Given changed source files, list the test files that depend on them. Use this to find which tests to update or add after editing.",
    parameters: `{
  /** Changed file paths (relative to the workspace, e.g. repo/src/index.ts). */
  files: string[];
  /** Maximum dependency traversal depth (default 5). */
  depth?: number;
  /** Glob for files that count as tests, e.g. *.spec.ts. */
  filter?: string;
  ${PROJECT_PATH_DOC}
  projectPath?: string;
}`,
    execute: async (args) => {
      const files = Array.isArray(args.files)
        ? args.files
            .map((file) => optionalText(file))
            .filter((file): file is string => file !== undefined)
            .map((file) => runner.toProjectRelative(file, "files"))
        : [];
      if (files.length === 0) {
        throw new Error("files is required");
      }
      const cliArgs = [...files, "--quiet"];
      pushOption(cliArgs, "--depth", optionalPositiveInt(args.depth, "depth"));
      pushOption(cliArgs, "--filter", optionalText(args.filter));
      return runner.run("affected", cliArgs, args.projectPath);
    },
  });

export const createCodegraphToolsWithRunner = (runner: CodegraphRunner): Tool[] =>
  [
    createCodegraphExploreWithRunner(runner),
    createCodegraphQuery(runner),
    createCodegraphNode(runner),
    createCodegraphFiles(runner),
    createCodegraphCallers(runner),
    createCodegraphCallees(runner),
    createCodegraphImpact(runner),
    createCodegraphAffected(runner),
  ] as Tool[];

export const createCodegraphTools = (deps: CodegraphDeps = {}): Tool[] =>
  createCodegraphToolsWithRunner(createCodegraphRunner(deps));
