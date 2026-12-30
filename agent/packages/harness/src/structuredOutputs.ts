import { parseType, toJsonSchema, typeDescription } from "@orchestraion/tools";

export type PortSchema = {
  readonly name: string;
  readonly schema: string;
};

export type HarnessOutputJsonSchema = {
  readonly type: "object";
  readonly properties: Readonly<Record<string, unknown>>;
  readonly required: readonly string[];
  readonly additionalProperties: false;
};

const isPlainObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);

const formatValue = (value: unknown): string => {
  if (typeof value === "string") {
    return value;
  }
  return JSON.stringify(value, null, 2);
};

const propertyDescriptions = (typescript: string): readonly string[] => {
  try {
    const type = parseType(typescript);
    const root = type.kind === "documented" ? type.type : type;
    if (root.kind !== "object") {
      return [];
    }
    return root.properties.flatMap((property) => {
      const description = property.description?.trim();
      if (description === undefined || description === "") {
        return [];
      }
      return [`${property.name}: ${description}`];
    });
  } catch {
    return [];
  }
};

const portDescription = (typescript: string): string | undefined => {
  try {
    const description = typeDescription(parseType(typescript))?.trim();
    if (description !== undefined && description !== "") {
      return description;
    }
  } catch {
    return undefined;
  }
  const properties = propertyDescriptions(typescript);
  return properties.length === 0 ? undefined : properties.join("; ");
};

/** Compose output ports into one strict object schema for Responses text.format. */
export const composeHarnessOutputJsonSchema = (
  ports: readonly PortSchema[],
): HarnessOutputJsonSchema | undefined => {
  if (ports.length === 0) {
    return undefined;
  }

  const properties: Record<string, unknown> = {};
  const required: string[] = [];

  for (const port of ports) {
    const name = port.name.trim();
    if (name === "") {
      throw new Error("Output port name is required for structured outputs");
    }
    if (Object.hasOwn(properties, name)) {
      throw new Error(`Duplicate output port name: ${name}`);
    }

    const schemaText = port.schema.trim();
    if (schemaText === "") {
      throw new Error(`Output port '${name}' schema is required for structured outputs`);
    }

    try {
      properties[name] = toJsonSchema(schemaText);
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(`Output port '${name}' schema is invalid: ${message}`);
    }

    required.push(name);
  }

  return {
    type: "object",
    properties,
    required,
    additionalProperties: false,
  };
};

/** Build the first user message from intentional input artifacts and their JSDoc. */
export const buildHarnessInputPrompt = (
  inputs: Readonly<Record<string, unknown>>,
  ports: readonly PortSchema[] = [],
): string => {
  const descriptions = new Map<string, string>();
  for (const port of ports) {
    const name = port.name.trim();
    if (name === "") {
      continue;
    }
    const description = portDescription(port.schema);
    if (description !== undefined) {
      descriptions.set(name, description);
    }
  }

  const entries = Object.entries(inputs);
  if (entries.length === 0) {
    return "";
  }

  if (entries.length === 1) {
    const [name, value] = entries[0]!;
    const description = descriptions.get(name);
    const body = formatValue(value);
    if (description === undefined) {
      return body;
    }
    return `${name}\n${description}\n\n${body}`;
  }

  return entries
    .map(([name, value]) => {
      const description = descriptions.get(name);
      const body = formatValue(value);
      if (description === undefined) {
        return `## ${name}\n\n${body}`;
      }
      return `## ${name}\n${description}\n\n${body}`;
    })
    .join("\n\n");
};

export const asResponseJsonSchema = (
  schema: HarnessOutputJsonSchema,
): { readonly [key: string]: unknown } => {
  if (!isPlainObject(schema)) {
    throw new Error("Structured output schema must be an object");
  }
  return schema as { readonly [key: string]: unknown };
};
