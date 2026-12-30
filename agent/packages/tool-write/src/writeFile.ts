import { mkdir, writeFile as writeFileFs } from "node:fs/promises";
import path from "node:path";

import { defineTool } from "@orchestraion/tools";

export type WriteFileArgs = {
  readonly path: string;
  readonly content: string;
};

export type WriteFileDeps = {
  readonly workspaceRoot?: string;
  readonly writeFile?: (filePath: string, content: string) => Promise<void>;
  readonly mkdir?: (dirPath: string) => Promise<void>;
};

const readWorkspaceRoot = (override?: string): string => {
  const fromEnv = process.env.ORCHESTRAION_WORKSPACE?.trim();
  const root = override?.trim() || fromEnv || process.cwd();
  return path.resolve(root);
};

const resolveUnderWorkspace = (workspaceRoot: string, filePath: string): string => {
  const trimmed = filePath.trim();
  if (!trimmed) {
    throw new Error("path is required");
  }

  const candidate = path.isAbsolute(trimmed)
    ? path.resolve(trimmed)
    : path.resolve(workspaceRoot, trimmed);
  const relative = path.relative(workspaceRoot, candidate);
  if (relative.startsWith("..") || path.isAbsolute(relative)) {
    throw new Error("path must resolve under ORCHESTRAION_WORKSPACE");
  }
  if (relative === "") {
    throw new Error("path must be a file under ORCHESTRAION_WORKSPACE");
  }
  return candidate;
};

export const createWriteFile = (deps: WriteFileDeps = {}) => {
  const write =
    deps.writeFile ??
    (async (filePath: string, content: string) => {
      await writeFileFs(filePath, content, "utf8");
    });
  const makeDir =
    deps.mkdir ??
    (async (dirPath: string) => {
      await mkdir(dirPath, { recursive: true });
    });
  const workspaceOverride = deps.workspaceRoot;

  const execute = async (args: WriteFileArgs): Promise<string> => {
    if (typeof args.content !== "string") {
      throw new Error("content must be a string");
    }
    if (typeof args.path !== "string") {
      throw new Error("path is required");
    }

    const workspaceRoot = readWorkspaceRoot(workspaceOverride);
    const absolute = resolveUnderWorkspace(workspaceRoot, args.path);
    await makeDir(path.dirname(absolute));
    await write(absolute, args.content);
    const relative = path.relative(workspaceRoot, absolute);
    return `wrote ${relative}`;
  };

  return defineTool<WriteFileArgs>({
    name: "write_file",
    description: "Write a UTF-8 file under the workspace root (creates parent directories)",
    parameters: "{ path: string; content: string }",
    execute,
  });
};

export const writeFile = createWriteFile();
