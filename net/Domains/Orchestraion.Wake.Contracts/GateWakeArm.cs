using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orchestraion.Wake.Contracts;

/// <summary>The <c>arm</c> object a gate script may return while it is not ready.</summary>
public sealed record GateWakeArm
{
    public required string Source { get; init; }
    public required JsonObject Match { get; init; }
}

public static class GateWakeArmParser
{
    /// <summary>
    /// Reads an optional <c>arm</c> from a gate result. Absent or null is fine.
    /// A present arm must be <c>{ source, match }</c>.
    /// </summary>
    public static bool TryRead(JsonObject answer, out GateWakeArm? arm, out string? error)
    {
        arm = null;
        error = null;
        if (!answer.TryGetPropertyValue("arm", out var node) || node is null)
        {
            return true;
        }

        if (node is not JsonObject obj)
        {
            error = "gate 'arm' must be an object with source and match when present";
            return false;
        }

        if (
            !obj.TryGetPropertyValue("source", out var sourceNode)
            || sourceNode is null
            || sourceNode.GetValueKind() != JsonValueKind.String
            || sourceNode.GetValue<string>().Trim() is not { Length: > 0 } source
        )
        {
            error = "gate 'arm.source' must be a non-empty string";
            return false;
        }

        if (!obj.TryGetPropertyValue("match", out var matchNode) || matchNode is not JsonObject match)
        {
            error = "gate 'arm.match' must be an object";
            return false;
        }

        arm = new GateWakeArm { Source = source, Match = match.DeepClone().AsObject() };
        return true;
    }
}
