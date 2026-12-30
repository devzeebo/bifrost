import { readFile as readFileFs } from "node:fs/promises";
import path from "node:path";

import { defineTool } from "@orchestraion/tools";

export type PrDiffArgs = {
  readonly path?: string;
  readonly offset?: number;
  readonly limit?: number;
};

export type PrDiffDeps = {
  readonly workspaceRoot?: string;
  readonly readFile?: (filePath: string) => Promise<string>;
};

const DIFF_FILE = "pr.diff";

const readWorkspaceRoot = (override?: string): string => {
  const fromEnv = process.env.ORCHESTRAION_WORKSPACE?.trim();
  const root = override?.trim() || fromEnv || process.cwd();
  return path.resolve(root);
};

const filterByPath = (diff: string, filePath: string): string => {
  const wanted = filePath.trim().replace(/^\.\//, "");
  if (wanted === "") {
    return diff;
  }

  const lines = diff.split("\n");
  const kept: string[] = [];
  let include = false;
  let sawFile = false;

  for (const line of lines) {
    if (line.startsWith("diff --git ")) {
      sawFile = true;
      include =
        line.includes(` a/${wanted} `) ||
        line.endsWith(` a/${wanted}`) ||
        line.includes(` b/${wanted} `) ||
        line.endsWith(` b/${wanted}`);
    }
    if (!sawFile || include) {
      kept.push(line);
    }
  }

  const text = kept.join("\n").trimEnd();
  return text === "" ? `No diff hunks for ${wanted}` : text;
};

const pageLines = (text: string, offset?: number, limit?: number): string => {
  if (offset === undefined && limit === undefined) {
    return text;
  }

  const start = offset ?? 0;
  if (!Number.isInteger(start) || start < 0) {
    throw new Error("offset must be a non-negative integer");
  }
  if (limit !== undefined && (!Number.isInteger(limit) || limit <= 0)) {
    throw new Error("limit must be a positive integer");
  }

  const lines = text.split("\n");
  const end = limit === undefined ? lines.length : start + limit;
  return lines.slice(start, end).join("\n");
};

export const createPrDiff = (deps: PrDiffDeps = {}) => {
  const read =
    deps.readFile ??
    (async (filePath: string) => {
      return await readFileFs(filePath, "utf8");
    });
  const workspaceOverride = deps.workspaceRoot;

  const execute = async (args: PrDiffArgs): Promise<string> => {
    const workspaceRoot = readWorkspaceRoot(workspaceOverride);
    const diffPath = path.join(workspaceRoot, DIFF_FILE);
    let diff: string;
    try {
      diff = await read(diffPath);
    } catch {
      throw new Error("pr.diff is missing from the workspace");
    }

    const filtered =
      typeof args.path === "string" && args.path.trim() !== ""
        ? filterByPath(diff, args.path)
        : diff;
    return pageLines(filtered, args.offset, args.limit);
  };

  return defineTool<PrDiffArgs>({
    name: "pr_diff",
    description:
      "Read the prepared pull request unified diff. Optional path limits the result to one file. Optional offset and limit page the result by line.",
    parameters: "{ path?: string; offset?: number; limit?: number }",
    execute,
  });
};

export const prDiff = createPrDiff();
