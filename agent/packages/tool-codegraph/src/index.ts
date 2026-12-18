import { createCodegraphRunner } from "./codegraphCli.ts";
import { createCodegraphToolsWithRunner } from "./codegraphTools.ts";

export { codegraphExplore, createCodegraphExplore } from "./codegraphExplore.ts";
export type {
  CodegraphExploreArgs,
  CodegraphExploreDeps,
  RunCommand,
  RunCommandResult,
} from "./codegraphExplore.ts";
export { createCodegraphRunner } from "./codegraphCli.ts";
export type { CodegraphDeps, CodegraphRunner } from "./codegraphCli.ts";
export {
  createCodegraphAffected,
  createCodegraphCallees,
  createCodegraphCallers,
  createCodegraphFiles,
  createCodegraphImpact,
  createCodegraphNode,
  createCodegraphQuery,
  createCodegraphTools,
  createCodegraphToolsWithRunner,
} from "./codegraphTools.ts";
export type {
  CodegraphAffectedArgs,
  CodegraphCallGraphArgs,
  CodegraphFilesArgs,
  CodegraphFilesFormat,
  CodegraphImpactArgs,
  CodegraphNodeArgs,
  CodegraphQueryArgs,
} from "./codegraphTools.ts";

const defaultRunner = createCodegraphRunner();

/** Call after the workspace changes (e.g. write_file) so the default tools sync the index first. */
export const markCodegraphStale = defaultRunner.markStale;

export default createCodegraphToolsWithRunner(defaultRunner);
