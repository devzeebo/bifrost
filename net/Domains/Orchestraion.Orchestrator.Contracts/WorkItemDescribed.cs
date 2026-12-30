using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orchestraion.Orchestrator.Contracts;

/// <summary>Workflow-agnostic signal naming a work item for operators.</summary>
public sealed record WorkItemDescribed
{
    public required Guid WorkItemId { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }

    /// <summary>Reads a one-line subtitle from work item data's string <c>goal</c> or <c>title</c>.</summary>
    public static string? SubtitleFrom(JsonNode? data)
    {
        if (data is not JsonObject obj)
        {
            return null;
        }

        foreach (var key in SubtitleKeys)
        {
            if (
                obj[key] is JsonValue value
                && value.GetValueKind() == JsonValueKind.String
                && value.GetValue<string>().Trim() is { Length: > 0 } text
            )
            {
                return text.Split('\n', 2)[0].Trim();
            }
        }

        return null;
    }

    static readonly string[] SubtitleKeys = ["goal", "title"];
}
