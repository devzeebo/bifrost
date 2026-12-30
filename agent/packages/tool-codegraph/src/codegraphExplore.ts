import { defineTool } from "@orchestraion/tools";

import { createCodegraphRunner, type CodegraphDeps, type CodegraphRunner } from "./codegraphCli.ts";

export type { RunCommand, RunCommandResult } from "./codegraphCli.ts";

export type CodegraphExploreArgs = {
  readonly query: string;
  readonly projectPath?: string;
  readonly maxFiles?: number;
};

export type CodegraphExploreDeps = CodegraphDeps;

export const createCodegraphExploreWithRunner = (runner: CodegraphRunner) => {
  const execute = async (args: CodegraphExploreArgs): Promise<string> => {
    const query = typeof args.query === "string" ? args.query.trim() : "";
    if (!query) {
      throw new Error("query is required");
    }

    const exploreArgs = [query];
    if (typeof args.maxFiles === "number" && Number.isFinite(args.maxFiles) && args.maxFiles > 0) {
      exploreArgs.push("--max-files", String(Math.floor(args.maxFiles)));
    }

    return runner.run("explore", exploreArgs, args.projectPath);
  };

  return defineTool<CodegraphExploreArgs>({
    name: "codegraph_explore",
    description:
      "Broad codebase survey via codegraph: returns full source of the most relevant symbols plus call paths for a natural-language query. Output is large; use it once to orient, then switch to the narrower codegraph_query / codegraph_node / codegraph_callers / codegraph_callees / codegraph_files tools. When the dump covers the flow you need, stop exploring and act.",
    parameters: `{
  /** Natural-language description or symbol names to survey. */
  query: string;
  /** Optional path under the workspace (jail check only; the whole workspace is always indexed). */
  projectPath?: string;
  /** Maximum number of files to include source from. */
  maxFiles?: number;
}`,
    execute,
  });
};

export const createCodegraphExplore = (deps: CodegraphExploreDeps = {}) =>
  createCodegraphExploreWithRunner(createCodegraphRunner(deps));

export const codegraphExplore = createCodegraphExplore();
