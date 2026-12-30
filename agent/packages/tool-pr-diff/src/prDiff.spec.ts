import { describe, expect } from "vite-plus/test";
import test, { withAspect } from "vitest-gwt";

import { createPrDiff, type PrDiffArgs } from "./prDiff.ts";

const SAMPLE = [
  "diff --git a/src/a.ts b/src/a.ts",
  "--- a/src/a.ts",
  "+++ b/src/a.ts",
  "@@ -1 +1 @@",
  "-old",
  "+new",
  "diff --git a/src/b.ts b/src/b.ts",
  "--- a/src/b.ts",
  "+++ b/src/b.ts",
  "@@ -1 +1 @@",
  "-keep",
  "+change",
].join("\n");

describe("prDiff", () => {
  withAspect(
    function (this: Context) {
      this.state = { diff: SAMPLE, missing: false, readPath: "" };
      this.tool = createPrDiff({
        workspaceRoot: "/workspace",
        readFile: async (filePath) => {
          this.state.readPath = filePath;
          if (this.state.missing) {
            throw new Error("ENOENT");
          }
          return this.state.diff;
        },
      });
      this.args = {};
    },
    function () {},
  );

  test("returns the prepared workspace diff", {
    given: {
      no_filters,
    },
    when: {
      the_tool_is_executed,
    },
    then: {
      the_workspace_diff_was_read,
      the_full_diff_is_returned,
    },
  });

  test("limits the diff to one file path", {
    given: {
      a_file_path,
    },
    when: {
      the_tool_is_executed,
    },
    then: {
      only_that_file_is_returned,
    },
  });

  test("pages the diff by line", {
    given: {
      a_line_page,
    },
    when: {
      the_tool_is_executed,
    },
    then: {
      the_requested_lines_are_returned,
    },
  });

  test("reports a missing prepared diff", {
    given: {
      the_diff_file_is_missing,
    },
    when: {
      the_tool_is_executed_catching_error,
    },
    then: {
      expect_missing_diff_error,
    },
  });
});

type Context = {
  tool: ReturnType<typeof createPrDiff>;
  args: PrDiffArgs;
  result: string;
  error: Error | undefined;
  state: { diff: string; missing: boolean; readPath: string };
};

function no_filters(this: Context) {
  this.args = {};
}

function a_file_path(this: Context) {
  this.args = { path: "src/a.ts" };
}

function a_line_page(this: Context) {
  this.args = { offset: 1, limit: 2 };
}

function the_diff_file_is_missing(this: Context) {
  this.state.missing = true;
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

function the_workspace_diff_was_read(this: Context) {
  expect(this.state.readPath).toBe("/workspace/pr.diff");
}

function the_full_diff_is_returned(this: Context) {
  expect(this.result).toBe(SAMPLE);
}

function only_that_file_is_returned(this: Context) {
  expect(this.result).toContain("src/a.ts");
  expect(this.result).not.toContain("src/b.ts");
}

function the_requested_lines_are_returned(this: Context) {
  expect(this.result).toBe("--- a/src/a.ts\n+++ b/src/a.ts");
}

function expect_missing_diff_error(this: Context) {
  expect(this.error).toBeInstanceOf(Error);
  expect(this.error?.message).toBe("pr.diff is missing from the workspace");
}
