using System.Text.Json;

namespace Orchestraion.Ai;

public sealed record ModelRequest
{
    /// <summary>When null or empty, <see cref="AiClientOptions.Model"/> is used.</summary>
    public string? Model { get; init; }
    public required IReadOnlyList<JsonElement> Input { get; init; }
    public required IReadOnlyList<FunctionTool> Tools { get; init; }

    /// <summary>
    /// Reserved for harness parity (engine affinity later); unused by the OpenAI client today.
    /// </summary>
    public required string SessionId { get; init; }
    public string? Instructions { get; init; }

    /// <summary>When set, requests structured output (<c>text.format</c> of type <c>json_schema</c>).</summary>
    public TextFormat? TextFormat { get; init; }
}

public sealed record TextFormat
{
    public required string Name { get; init; }
    public required bool Strict { get; init; }
    public required JsonElement Schema { get; init; }
}

public sealed record FunctionTool
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required bool Strict { get; init; }
    public required JsonElement Parameters { get; init; }
}

public sealed record ModelResponse
{
    public required string Status { get; init; }
    public required IReadOnlyList<JsonElement> Output { get; init; }
    public LineUsage? Usage { get; init; }

    /// <summary>
    /// Joins the <c>output_text</c> parts of every <c>message</c> item in <see cref="Output"/>,
    /// matching the client-side <c>output_text</c> property in OpenAI SDKs.
    /// </summary>
    public string OutputText =>
        string.Concat(
            Output
                .Where(item => Kind(item) == "message")
                .SelectMany(item =>
                    item.TryGetProperty("content", out var content)
                    && content.ValueKind == JsonValueKind.Array
                        ? content.EnumerateArray()
                        : Enumerable.Empty<JsonElement>()
                )
                .Where(part => Kind(part) == "output_text")
                .Select(part =>
                    part.TryGetProperty("text", out var text)
                    && text.ValueKind == JsonValueKind.String
                        ? text.GetString()
                        : null
                )
        );

    static string? Kind(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty("type", out var type)
        && type.ValueKind == JsonValueKind.String
            ? type.GetString()
            : null;
}

public interface IModelClient
{
    Task<ModelResponse> CreateResponse(ModelRequest request, CancellationToken ct = default);
}
