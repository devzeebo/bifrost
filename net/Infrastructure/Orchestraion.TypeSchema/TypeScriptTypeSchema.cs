using System.Text.Json.Nodes;

namespace Orchestraion.TypeSchema;

/// <summary>
/// TypeScript type expression dialect ↔ JSON Schema.
/// TypeScript is the source of truth; JSON Schema is operational.
/// Stored form is minified; use <see cref="Pretty"/> for UI display.
/// </summary>
public static class TypeScriptTypeSchema
{
    /// <summary>Parse and minify (canonical storage form).</summary>
    public static string Normalize(string? typescript) =>
        TypeFormatter.Minify(TypeParser.Parse(typescript));

    /// <summary>Parse and pretty-print (UI form).</summary>
    public static string Pretty(string? typescript) =>
        TypeFormatter.Pretty(TypeParser.Parse(typescript));

    public static JsonNode ToJsonSchema(string? typescript) =>
        JsonSchemaConverter.ToJsonSchema(TypeParser.Parse(typescript));

    public static string FromJsonSchema(JsonNode schema) =>
        TypeFormatter.Minify(JsonSchemaConverter.FromJsonSchema(schema));

    /// <summary>
    /// Coerce a stored schema value (legacy JSON Schema or TypeScript type string)
    /// into a minified TypeScript type expression.
    /// </summary>
    public static string CoerceToTypeScript(JsonNode? value)
    {
        if (value is null)
        {
            throw new TypeSchemaException("Schema is missing");
        }

        if (value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var typescript))
        {
            return Normalize(typescript);
        }

        return FromJsonSchema(value);
    }

    public static bool TryCoerceToTypeScript(JsonNode? value, out string typescript, out string? error)
    {
        try
        {
            typescript = CoerceToTypeScript(value);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is TypeSchemaException or System.Text.Json.JsonException)
        {
            typescript = "";
            error = ex.Message;
            return false;
        }
    }
}
