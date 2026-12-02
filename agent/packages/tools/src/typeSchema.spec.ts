import { readdirSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

import { describe, expect } from "vite-plus/test";
import test from "vitest-gwt";

import {
  fromJsonSchema,
  normalizeTypeScript,
  prettyTypeScript,
  toJsonSchema,
  type JsonSchema,
} from "../../../../lib/type-schema/src/index.ts";

const fixturesDir = join(
  dirname(fileURLToPath(import.meta.url)),
  "../../../../lib/type-schema/fixtures",
);

type Fixture = {
  readonly fileName: string;
  readonly typescript: string;
  readonly jsonSchema: JsonSchema;
};

const fixtures: readonly Fixture[] = readdirSync(fixturesDir)
  .filter((name) => name.endsWith(".json"))
  .sort((a, b) => a.localeCompare(b))
  .map((fileName) => {
    const parsed = JSON.parse(readFileSync(join(fixturesDir, fileName), "utf8")) as {
      typescript: string;
      jsonSchema: JsonSchema;
    };
    return {
      fileName,
      typescript: parsed.typescript,
      jsonSchema: parsed.jsonSchema,
    };
  });

describe("type-schema fixtures", () => {
  for (const fixture of fixtures) {
    test(`round-trips ${fixture.fileName}`, {
      given: {
        the_fixture: function the_fixture(this: Context) {
          this.fixture = fixture;
        },
      },
      when: {
        converting_both_directions,
      },
      then: {
        fixtures_match,
      },
    });
  }
});

type Context = {
  fixture: Fixture;
  normalized: string;
  converted: JsonSchema;
  fromJson: string;
};

function converting_both_directions(this: Context) {
  this.normalized = normalizeTypeScript(this.fixture.typescript);
  this.converted = toJsonSchema(this.fixture.typescript);
  this.fromJson = fromJsonSchema(this.fixture.jsonSchema);
}

function fixtures_match(this: Context) {
  expect(this.normalized).toBe(this.fixture.typescript);
  expect(this.converted).toEqual(this.fixture.jsonSchema);
  expect(this.fromJson).toBe(this.normalized);
  expect(toJsonSchema(this.fromJson)).toEqual(this.fixture.jsonSchema);
}

describe("type-schema pretty print", () => {
  test("pretty-prints object properties on separate lines", {
    given: {
      a_spaced_object_type,
    },
    when: {
      pretty_printing,
    },
    then: {
      object_is_multiline,
    },
  });
});

type PrettyContext = {
  input: string;
  pretty: string;
  minified: string;
};

function a_spaced_object_type(this: PrettyContext) {
  this.input = "{ title: string; count?: number }";
}

function pretty_printing(this: PrettyContext) {
  this.pretty = prettyTypeScript(this.input);
  this.minified = normalizeTypeScript(this.input);
}

function object_is_multiline(this: PrettyContext) {
  expect(this.minified).toBe("{title:string;count?:number}");
  expect(this.pretty).toBe("{\n  title: string;\n  count?: number;\n}");
}
