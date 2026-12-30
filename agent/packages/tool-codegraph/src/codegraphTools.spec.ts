import { describe, expect } from "vite-plus/test";
import test, { withAspect } from "vitest-gwt";

import { createCodegraphRunner, type RunCommandResult } from "./codegraphCli.ts";
import { createCodegraphToolsWithRunner } from "./codegraphTools.ts";

describe("codegraphTools", () => {
  withAspect(
    function (this: Context) {
      this.calls = [];
      this.runner = createCodegraphRunner({
        workspaceRoot: "/workspace",
        runCommand: async (file, args) => {
          this.calls.push([file, [...args]]);
          if (args[0] === "status") {
            return statusResult(readyStatus());
          }
          return { stdout: "output", stderr: "", exitCode: 0 };
        },
        pathExists: async () => true,
        sleep: async () => {},
      });
      this.tools = createCodegraphToolsWithRunner(this.runner);
      this.results = [];
    },
    function () {},
  );

  test("exposes all codegraph tools", {
    when: {
      nothing_is_executed,
    },
    then: {
      the_tool_names_are_listed,
      every_tool_has_a_strict_schema,
    },
  });

  test("maps query arguments", {
    given: {
      query_call,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      query_command_was_run,
    },
  });

  test("maps node file mode with workspace-relative file", {
    given: {
      node_file_call,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      node_file_command_was_run,
    },
  });

  test("maps node symbol mode", {
    given: {
      node_symbol_call,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      node_symbol_command_was_run,
    },
  });

  test("maps files arguments", {
    given: {
      files_call,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      files_command_was_run,
    },
  });

  test("maps callers, callees, and impact arguments", {
    given: {
      call_graph_calls,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      the_call_graph_commands_were_run,
    },
  });

  test("maps affected files to workspace-relative paths in quiet mode", {
    given: {
      affected_call,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      affected_command_was_run,
    },
  });

  test("parallel calls share one index check", {
    given: {
      two_parallel_calls,
    },
    when: {
      the_calls_are_executed_in_parallel,
    },
    then: {
      status_was_checked_once,
    },
  });

  test("does not sync when nothing was written", {
    given: {
      two_sequential_calls,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      no_sync_was_run,
    },
  });

  test("syncs once before the next call after writes", {
    given: {
      two_sequential_calls,
      the_workspace_was_written_twice,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      one_sync_ran_before_the_first_command,
    },
  });

  test("parallel calls after a write share one sync", {
    given: {
      two_parallel_calls,
      the_workspace_was_written_twice,
    },
    when: {
      the_calls_are_executed_in_parallel,
    },
    then: {
      one_sync_was_run,
    },
  });

  test("rejects node call without name or file", {
    given: {
      node_without_target,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      expect_node_target_error,
    },
  });

  test("rejects file outside workspace", {
    given: {
      node_outside_workspace,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      expect_file_escape_error,
    },
  });

  test("rejects empty affected file list", {
    given: {
      affected_without_files,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      expect_affected_files_error,
    },
  });

  test("rejects non-positive limits", {
    given: {
      query_with_zero_limit,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      expect_limit_error,
    },
  });

  test("rejects unknown files format", {
    given: {
      files_with_bad_format,
    },
    when: {
      the_calls_are_executed,
    },
    then: {
      expect_format_error,
    },
  });
});

type ToolCall = [string, Record<string, unknown>];

type Context = {
  runner: ReturnType<typeof createCodegraphRunner>;
  tools: ReturnType<typeof createCodegraphToolsWithRunner>;
  pending: ToolCall[];
  results: string[];
  error: Error | undefined;
  calls: Array<[string, string[]]>;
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

function toolNamed(context: Context, name: string) {
  const tool = context.tools.find((candidate) => candidate.name === name);
  if (tool === undefined) {
    throw new Error(`missing tool ${name}`);
  }
  return tool;
}

function expect_last_command(context: Context, expected: string[]) {
  expect(context.error).toBeUndefined();
  expect(nonStatusCalls(context).at(-1)).toEqual(expected);
  expect(context.results.at(-1)).toBe("output");
}

function nonStatusCalls(context: Context) {
  return context.calls.filter(([, args]) => args[0] !== "status").map(([, args]) => args);
}

function query_call(this: Context) {
  this.pending = [["codegraph_query", { search: "WorkItemsBoard", limit: 5, kind: "component" }]];
}

function node_file_call(this: Context) {
  this.pending = [
    [
      "codegraph_node",
      {
        file: "/workspace/repo/web/src/App.tsx",
        offset: 10,
        limit: 40,
        symbolsOnly: true,
      },
    ],
  ];
}

function node_symbol_call(this: Context) {
  this.pending = [["codegraph_node", { name: "useWorkItemsBoard" }]];
}

function files_call(this: Context) {
  this.pending = [
    [
      "codegraph_files",
      {
        filter: "repo/web/",
        pattern: "*.tsx",
        tests: false,
        format: "flat",
        maxDepth: 3,
      },
    ],
  ];
}

function call_graph_calls(this: Context) {
  this.pending = [
    ["codegraph_callers", { symbol: "hideAll", file: "board.ts", limit: 3 }],
    ["codegraph_callees", { symbol: "hideAll" }],
    ["codegraph_impact", { symbol: "hideAll", depth: 4 }],
  ];
}

function affected_call(this: Context) {
  this.pending = [
    [
      "codegraph_affected",
      {
        files: ["repo/src/a.ts", "/workspace/repo/src/b.ts", " "],
        depth: 2,
        filter: "*.spec.ts",
      },
    ],
  ];
}

function two_parallel_calls(this: Context) {
  this.pending = [
    ["codegraph_query", { search: "a" }],
    ["codegraph_callers", { symbol: "b" }],
  ];
}

function two_sequential_calls(this: Context) {
  this.pending = [
    ["codegraph_query", { search: "a" }],
    ["codegraph_callers", { symbol: "b" }],
  ];
}

function the_workspace_was_written_twice(this: Context) {
  this.runner.markStale();
  this.runner.markStale();
}

function node_without_target(this: Context) {
  this.pending = [["codegraph_node", { symbolsOnly: true }]];
}

function node_outside_workspace(this: Context) {
  this.pending = [["codegraph_node", { file: "/etc/passwd" }]];
}

function affected_without_files(this: Context) {
  this.pending = [["codegraph_affected", { files: [" "] }]];
}

function query_with_zero_limit(this: Context) {
  this.pending = [["codegraph_query", { search: "a", limit: 0 }]];
}

function files_with_bad_format(this: Context) {
  this.pending = [["codegraph_files", { format: "list" }]];
}

function nothing_is_executed(this: Context) {}

async function the_calls_are_executed(this: Context) {
  try {
    for (const [name, args] of this.pending) {
      this.results.push(await toolNamed(this, name).execute(args as never));
    }
    this.error = undefined;
  } catch (error) {
    this.error = error instanceof Error ? error : new Error(String(error));
  }
}

async function the_calls_are_executed_in_parallel(this: Context) {
  this.results = await Promise.all(
    this.pending.map(([name, args]) =>
      Promise.resolve(toolNamed(this, name).execute(args as never)),
    ),
  );
}

function the_tool_names_are_listed(this: Context) {
  expect(this.tools.map((tool) => tool.name)).toEqual([
    "codegraph_explore",
    "codegraph_query",
    "codegraph_node",
    "codegraph_files",
    "codegraph_callers",
    "codegraph_callees",
    "codegraph_impact",
    "codegraph_affected",
  ]);
}

function every_tool_has_a_strict_schema(this: Context) {
  for (const tool of this.tools) {
    expect(tool.jsonSchema.type).toBe("object");
    expect(tool.jsonSchema.additionalProperties).toBe(false);
    expect(Object.keys(tool.jsonSchema.properties)).toContain("projectPath");
  }
}

function query_command_was_run(this: Context) {
  expect_last_command(this, [
    "query",
    "WorkItemsBoard",
    "--limit",
    "5",
    "--kind",
    "component",
    "--path",
    "/workspace",
  ]);
}

function node_file_command_was_run(this: Context) {
  expect_last_command(this, [
    "node",
    "--file",
    "repo/web/src/App.tsx",
    "--offset",
    "10",
    "--limit",
    "40",
    "--symbols-only",
    "--path",
    "/workspace",
  ]);
}

function node_symbol_command_was_run(this: Context) {
  expect_last_command(this, ["node", "useWorkItemsBoard", "--path", "/workspace"]);
}

function files_command_was_run(this: Context) {
  expect_last_command(this, [
    "files",
    "--filter",
    "repo/web",
    "--pattern",
    "*.tsx",
    "--no-tests",
    "--format",
    "flat",
    "--max-depth",
    "3",
    "--path",
    "/workspace",
  ]);
}

function affected_command_was_run(this: Context) {
  expect_last_command(this, [
    "affected",
    "repo/src/a.ts",
    "repo/src/b.ts",
    "--quiet",
    "--depth",
    "2",
    "--filter",
    "*.spec.ts",
    "--path",
    "/workspace",
  ]);
}

function the_call_graph_commands_were_run(this: Context) {
  expect(this.error).toBeUndefined();
  expect(nonStatusCalls(this)).toEqual([
    ["callers", "hideAll", "--file", "board.ts", "--limit", "3", "--path", "/workspace"],
    ["callees", "hideAll", "--path", "/workspace"],
    ["impact", "hideAll", "--depth", "4", "--path", "/workspace"],
  ]);
}

function syncCalls(context: Context) {
  return context.calls.filter(([, args]) => args[0] === "sync");
}

function no_sync_was_run(this: Context) {
  expect(this.error).toBeUndefined();
  expect(syncCalls(this)).toEqual([]);
}

function one_sync_ran_before_the_first_command(this: Context) {
  expect(this.error).toBeUndefined();
  expect(nonStatusCalls(this)).toEqual([
    ["sync", "/workspace"],
    ["query", "a", "--path", "/workspace"],
    ["callers", "b", "--path", "/workspace"],
  ]);
}

function one_sync_was_run(this: Context) {
  expect(syncCalls(this)).toEqual([["codegraph", ["sync", "/workspace"]]]);
  expect(this.results).toEqual(["output", "output"]);
}

function status_was_checked_once(this: Context) {
  expect(this.calls.filter(([, args]) => args[0] === "status")).toHaveLength(1);
  expect(this.results).toEqual(["output", "output"]);
}

function expect_error(context: Context, message: string) {
  expect(context.error).toBeInstanceOf(Error);
  expect(context.error?.message).toBe(message);
}

function expect_node_target_error(this: Context) {
  expect_error(this, "name or file is required");
}

function expect_file_escape_error(this: Context) {
  expect_error(this, "file must resolve under ORCHESTRAION_WORKSPACE");
}

function expect_affected_files_error(this: Context) {
  expect_error(this, "files is required");
}

function expect_limit_error(this: Context) {
  expect_error(this, "limit must be a positive integer");
}

function expect_format_error(this: Context) {
  expect_error(this, "format must be one of tree, flat, grouped, package");
}
