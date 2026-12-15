import { describe, expect } from "vite-plus/test";
import test, { withAspect } from "vitest-gwt";

import {
  createWriteFile,
  type WriteFileArgs,
} from "./writeFile.ts";

describe("writeFile", () => {
  withAspect(
    function (this: Context) {
      this.writes = [];
      this.mkdirs = [];
      this.tool = createWriteFile({
        workspaceRoot: "/workspace",
        writeFile: async (filePath, content) => {
          this.writes.push([filePath, content]);
        },
        mkdir: async (dirPath) => {
          this.mkdirs.push(dirPath);
        },
      });
      this.args = { path: "src/a.ts", content: "export {}\n" };
    },
    function () {},
  );

  test("writes a relative path under the workspace", {
    given: {
      relative_file,
    },
    when: {
      the_tool_is_executed,
    },
    then: {
      parents_were_created,
      file_was_written,
      result_names_relative_path,
    },
  });

  test("rejects path escape via parent segments", {
    given: {
      escaping_path,
    },
    when: {
      the_tool_is_executed_catching_error,
    },
    then: {
      expect_escape_error,
    },
  });

  test("rejects absolute path outside workspace", {
    given: {
      absolute_outside,
    },
    when: {
      the_tool_is_executed_catching_error,
    },
    then: {
      expect_escape_error,
    },
  });
});

type Context = {
  tool: ReturnType<typeof createWriteFile>;
  args: WriteFileArgs;
  result: string;
  error: Error | undefined;
  writes: Array<[string, string]>;
  mkdirs: string[];
};

function relative_file(this: Context) {
  this.args = { path: "src/a.ts", content: "export {}\n" };
}

function escaping_path(this: Context) {
  this.args = { path: "../secret", content: "x" };
}

function absolute_outside(this: Context) {
  this.args = { path: "/etc/passwd", content: "x" };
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

function parents_were_created(this: Context) {
  expect(this.mkdirs).toEqual(["/workspace/src"]);
}

function file_was_written(this: Context) {
  expect(this.writes).toEqual([["/workspace/src/a.ts", "export {}\n"]]);
}

function result_names_relative_path(this: Context) {
  expect(this.result).toBe("wrote src/a.ts");
}

function expect_escape_error(this: Context) {
  expect(this.error).toBeInstanceOf(Error);
  expect(this.error?.message).toBe("path must resolve under BIFROST_WORKSPACE");
}
