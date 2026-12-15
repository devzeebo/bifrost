import { describe, expect } from "vite-plus/test";
import test from "vitest-gwt";

import { buildHarnessInputPrompt, composeHarnessOutputJsonSchema } from "./structuredOutputs.ts";

describe("composeHarnessOutputJsonSchema", () => {
  test("composes documented output ports into a strict object schema", {
    given: {
      documented_output_ports,
    },
    when: {
      the_output_schema_is_composed,
    },
    then: {
      the_schema_requires_every_port,
    },
  });

  test("returns undefined when there are no output ports", {
    given: {
      no_output_ports,
    },
    when: {
      the_output_schema_is_composed,
    },
    then: {
      the_schema_is_undefined,
    },
  });
});

describe("buildHarnessInputPrompt", () => {
  test("includes JSDoc descriptions with input values", {
    given: {
      documented_inputs,
    },
    when: {
      the_prompt_is_built,
    },
    then: {
      the_prompt_includes_descriptions_and_values,
    },
  });

  test("returns a single string input body when it is the only port", {
    given: {
      a_single_documented_string_input,
    },
    when: {
      the_prompt_is_built,
    },
    then: {
      the_prompt_is_labeled_with_the_description,
    },
  });
});

type Context = {
  ports: { name: string; schema: string }[];
  inputs: Record<string, unknown>;
  schema: ReturnType<typeof composeHarnessOutputJsonSchema>;
  prompt: string;
};

function documented_output_ports(this: Context) {
  this.ports = [
    { name: "summary", schema: "/** Short summary of changes */string" },
    {
      name: "files",
      schema: "{/** Relative paths touched */paths:string[]}",
    },
  ];
}

function no_output_ports(this: Context) {
  this.ports = [];
}

function documented_inputs(this: Context) {
  this.inputs = {
    goal: "Ship the feature",
    plan: "1. Explore\n2. Implement",
  };
  this.ports = [
    { name: "goal", schema: "/** User goal for this run */string" },
    { name: "plan", schema: "/** Approved implementation plan */string" },
  ];
}

function a_single_documented_string_input(this: Context) {
  this.inputs = { prompt: "Do the work" };
  this.ports = [{ name: "prompt", schema: "/** Approved plan text */string" }];
}

function the_output_schema_is_composed(this: Context) {
  this.schema = composeHarnessOutputJsonSchema(this.ports);
}

function the_prompt_is_built(this: Context) {
  this.prompt = buildHarnessInputPrompt(this.inputs, this.ports);
}

function the_schema_requires_every_port(this: Context) {
  expect(this.schema).toEqual({
    type: "object",
    properties: {
      summary: { type: "string", description: "Short summary of changes" },
      files: {
        type: "object",
        properties: {
          paths: {
            type: "array",
            items: { type: "string" },
            description: "Relative paths touched",
          },
        },
        required: ["paths"],
        additionalProperties: false,
      },
    },
    required: ["summary", "files"],
    additionalProperties: false,
  });
}

function the_schema_is_undefined(this: Context) {
  expect(this.schema).toBeUndefined();
}

function the_prompt_includes_descriptions_and_values(this: Context) {
  expect(this.prompt).toBe(
    [
      "## goal",
      "User goal for this run",
      "",
      "Ship the feature",
      "",
      "## plan",
      "Approved implementation plan",
      "",
      "1. Explore\n2. Implement",
    ].join("\n"),
  );
}

function the_prompt_is_labeled_with_the_description(this: Context) {
  expect(this.prompt).toBe("prompt\nApproved plan text\n\nDo the work");
}
