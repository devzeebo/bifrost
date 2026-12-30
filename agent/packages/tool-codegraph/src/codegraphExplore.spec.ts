import { describe, expect } from "vite-plus/test";
import test, { withAspect } from "vitest-gwt";

import {
  createCodegraphExplore,
  type CodegraphExploreArgs,
  type RunCommandResult,
} from "./codegraphExplore.ts";

describe("codegraphExplore", () => {
  withAspect(
    function (this: Context) {
      this.calls = [];
      this.exists = new Set<string>();
      this.commandResults = [];
      this.tool = createCodegraphExplore({
        workspaceRoot: "/workspace",
        runCommand: async (file, args) => {
          this.calls.push([file, [...args]]);
          if (this.commandResults.length > 0) {
            return this.commandResults.shift()!;
          }
          return { stdout: "", stderr: "unexpected command", exitCode: 1 };
        },
        pathExists: async (target) => this.exists.has(target),
        // Polling uses real async; tests resolve status results immediately.
        sleep: async () => {},
      });
      this.args = { query: "AuthService" };
    },
    function () {},
  );

  test("inits when index is missing then explores once ready", {
    given: {
      missing_index_with_init_poll_and_explore_results,
    },
    when: {
      the_tool_is_executed,
    },
    then: {
      init_status_poll_then_explore_were_run,
      the_result_is_symbols,
    },
  });

  test("skips init when index is already ready", {
    given: {
      ready_index_with_status_and_explore_results,
    },
    when: {
      the_tool_is_executed,
    },
    then: {
      status_then_explore_were_run,
      the_result_is_symbols,
    },
  });

  test("defaults projectPath to workspace root even when repo exists", {
    given: {
      repo_and_ready_index_with_explore_results,
    },
    when: {
      the_tool_is_executed,
    },
    then: {
      explore_used_workspace_path,
    },
  });

  test("indexes workspace root even when projectPath is ./repo", {
    given: {
      explicit_repo_project_path_with_ready_index,
    },
    when: {
      the_tool_is_executed,
    },
    then: {
      explore_used_workspace_path,
    },
  });

  test("rebuilds when an empty incomplete index exists", {
    given: {
      empty_index_with_rebuild_results,
    },
    when: {
      the_tool_is_executed,
    },
    then: {
      index_rebuild_was_run,
      the_result_is_symbols,
    },
  });

  test("rejects empty query", {
    given: {
      empty_query,
    },
    when: {
      the_tool_is_executed_catching_error,
    },
    then: {
      expect_query_error,
    },
  });

  test("rejects projectPath outside workspace", {
    given: {
      outside_project_path,
    },
    when: {
      the_tool_is_executed_catching_error,
    },
    then: {
      expect_project_path_error,
    },
  });
});

type Context = {
  tool: ReturnType<typeof createCodegraphExplore>;
  args: CodegraphExploreArgs;
  result: string;
  error: Error | undefined;
  calls: Array<[string, string[]]>;
  exists: Set<string>;
  commandResults: RunCommandResult[];
};

function statusResult(body: unknown): RunCommandResult {
  return { stdout: `${JSON.stringify(body)}\n`, stderr: "", exitCode: 0 };
}

function readyStatus() {
  return {
    initialized: true,
    fileCount: 10,
    rebuildInProgress: false,
    index: { state: "complete" },
  };
}

function indexingStatus() {
  return {
    initialized: true,
    fileCount: 0,
    rebuildInProgress: false,
    index: { state: "indexing" },
    pendingChanges: { added: 100 },
  };
}

async function missing_index_with_init_poll_and_explore_results(this: Context) {
  this.exists.clear();
  this.commandResults.length = 0;
  this.commandResults.push(
    { stdout: "Initialized\n", stderr: "", exitCode: 0 },
    statusResult(indexingStatus()),
    statusResult(readyStatus()),
    { stdout: "symbols", stderr: "", exitCode: 0 },
  );
}

async function ready_index_with_status_and_explore_results(this: Context) {
  this.exists.add("/workspace/.codegraph");
  this.commandResults.length = 0;
  this.commandResults.push(statusResult(readyStatus()), {
    stdout: "symbols",
    stderr: "",
    exitCode: 0,
  });
}

async function repo_and_ready_index_with_explore_results(this: Context) {
  this.exists.add("/workspace/repo");
  this.exists.add("/workspace/.codegraph");
  this.commandResults.length = 0;
  this.commandResults.push(statusResult(readyStatus()), {
    stdout: "symbols",
    stderr: "",
    exitCode: 0,
  });
}

async function explicit_repo_project_path_with_ready_index(this: Context) {
  this.exists.add("/workspace/repo");
  this.exists.add("/workspace/.codegraph");
  this.args = { query: "AuthService", projectPath: "./repo" };
  this.commandResults.length = 0;
  this.commandResults.push(statusResult(readyStatus()), {
    stdout: "symbols",
    stderr: "",
    exitCode: 0,
  });
}

async function empty_index_with_rebuild_results(this: Context) {
  this.exists.add("/workspace/.codegraph");
  this.commandResults.length = 0;
  this.commandResults.push(
    statusResult(indexingStatus()),
    { stdout: "Indexed\n", stderr: "", exitCode: 0 },
    statusResult(readyStatus()),
    { stdout: "symbols", stderr: "", exitCode: 0 },
  );
}

async function empty_query(this: Context) {
  this.args = { query: "  " };
}

async function outside_project_path(this: Context) {
  this.args = {
    query: "AuthService",
    projectPath: "/var/lib/orchestraion/.workflows/other",
  };
}

async function the_tool_is_executed(this: Context) {
  this.result = await this.tool.execute(this.args);
}

async function the_tool_is_executed_catching_error(this: Context) {
  try {
    await this.tool.execute(this.args);
    this.error = undefined;
  } catch (error) {
    this.error = error instanceof Error ? error : new Error(String(error));
  }
}

function init_status_poll_then_explore_were_run(this: Context) {
  expect(this.calls).toEqual([
    ["codegraph", ["init", "-y", "--local-only", "/workspace"]],
    ["codegraph", ["status", "/workspace", "--json"]],
    ["codegraph", ["status", "/workspace", "--json"]],
    ["codegraph", ["explore", "AuthService", "--path", "/workspace"]],
  ]);
}

function status_then_explore_were_run(this: Context) {
  expect(this.calls).toEqual([
    ["codegraph", ["status", "/workspace", "--json"]],
    ["codegraph", ["explore", "AuthService", "--path", "/workspace"]],
  ]);
}

function explore_used_workspace_path(this: Context) {
  expect(this.calls.at(-1)).toEqual([
    "codegraph",
    ["explore", "AuthService", "--path", "/workspace"],
  ]);
}

function index_rebuild_was_run(this: Context) {
  expect(this.calls).toEqual([
    ["codegraph", ["status", "/workspace", "--json"]],
    ["codegraph", ["index", "/workspace"]],
    ["codegraph", ["status", "/workspace", "--json"]],
    ["codegraph", ["explore", "AuthService", "--path", "/workspace"]],
  ]);
}

function the_result_is_symbols(this: Context) {
  expect(this.result).toBe("symbols");
}

function expect_query_error(this: Context) {
  expect(this.error).toBeInstanceOf(Error);
  expect(this.error?.message).toBe("query is required");
}

function expect_project_path_error(this: Context) {
  expect(this.error).toBeInstanceOf(Error);
  expect(this.error?.message).toBe("projectPath must resolve under ORCHESTRAION_WORKSPACE");
}
