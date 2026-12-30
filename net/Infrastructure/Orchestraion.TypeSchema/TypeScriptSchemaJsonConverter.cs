using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Orchestraion.TypeSchema;

/// <summary>
/// Reads legacy JSON Schema booleans/objects or TypeScript type strings;
/// always writes a TypeScript type string.
/// </summary>
public sealed class TypeScriptSchemaJsonConverter : JsonConverter<string>
{
    public override string Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return TypeScriptTypeSchema.Normalize(reader.GetString()!);
            case JsonTokenType.True:
                return "unknown";
            case JsonTokenType.False:
                return "never";
            case JsonTokenType.StartObject:
            {
                var node = JsonNode.Parse(ref reader)!;
                return TypeScriptTypeSchema.FromJsonSchema(node);
            }
            case JsonTokenType.Null:
                throw new JsonException("Schema must not be null");
            default:
                throw new JsonException(
                    $"Unexpected token '{reader.TokenType}' for TypeScript schema"
                );
        }
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
