import {
  normalizeTypeScript,
  parseType,
  toJsonSchema,
  type JsonSchema as DialectJsonSchema,
} from "../../../../lib/type-schema/src/index.ts";

export type JsonSchema =
  | {
      readonly type: "string" | "number" | "boolean" | "integer";
      readonly description?: string;
    }
  | JsonObjectSchema
  | {
      readonly type: "array";
      readonly items: JsonSchema;
      readonly description?: string;
    };

export type JsonObjectSchema = {
  readonly type: "object";
  readonly properties: Readonly<Record<string, JsonSchema>>;
  readonly required: readonly string[];
  readonly additionalProperties: false;
  readonly description?: string;
};

export type Tool<TArgs = unknown> = {
  readonly name: string;
  readonly description: string;
  /** TypeScript type expression (source of truth). */
  readonly parameters: string;
  /** Derived JSON Schema for OpenAI strict function tools. */
  readonly jsonSchema: JsonObjectSchema;
  readonly execute: (args: TArgs) => Promise<string> | string;
};

type ToolDefinition<TArgs> = {
  readonly name: string;
  readonly description: string;
  readonly parameters: string;
  readonly execute: (args: TArgs) => Promise<string> | string;
};

const strictSchemaMessage = "Tool parameters must be a strict object TypeScript type";

const asJsonObjectSchema = (schema: DialectJsonSchema): JsonObjectSchema => {
  if (typeof schema !== "object" || schema === null || Array.isArray(schema)) {
    throw new Error(strictSchemaMessage);
  }
  if (
    schema.type !== "object" ||
    schema.additionalProperties !== false ||
    schema.properties === undefined ||
    typeof schema.properties !== "object" ||
    schema.properties === null
  ) {
    throw new Error(strictSchemaMessage);
  }

  const required = Array.isArray(schema.required)
    ? schema.required.filter((name): name is string => typeof name === "string")
    : [];

  return {
    type: "object",
    properties: schema.properties as Readonly<Record<string, JsonSchema>>,
    required,
    additionalProperties: false,
    ...(typeof schema.description === "string" ? { description: schema.description } : {}),
  };
};

export const defineTool = <TArgs>(definition: ToolDefinition<TArgs>): Tool<TArgs> => {
  if (definition.name.trim() === "") {
    throw new Error("Tool name is required");
  }
  if (definition.description.trim() === "") {
    throw new Error("Tool description is required");
  }
  if (definition.parameters.trim() === "") {
    throw new Error("Tool parameters type is required");
  }

  let ast;
  try {
    ast = parseType(definition.parameters);
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    throw new Error(`${strictSchemaMessage}: ${message}`);
  }

  if (ast.kind !== "object" && ast.kind !== "record") {
    throw new Error(strictSchemaMessage);
  }

  const parameters = normalizeTypeScript(definition.parameters);
  const jsonSchema = asJsonObjectSchema(toJsonSchema(parameters));

  return {
    name: definition.name,
    description: definition.description,
    parameters,
    jsonSchema,
    execute: definition.execute,
  };
};
