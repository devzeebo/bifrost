using System.Text.Json.Nodes;

namespace Orchestraion.Wake.Contracts;

/// <summary>
/// Asks a platform service to wake <see cref="NodeId"/> when a delivery matches
/// <see cref="Match"/>. Engines publish this without reading <see cref="Match"/>.
/// Re-arming the same work item and node replaces the previous match.
/// </summary>
public sealed record ArmNodeWake
{
    public required Guid WorkItemId { get; init; }
    public required Guid NodeId { get; init; }

    /// <summary>Platform that should store the arm, for example <c>github</c>.</summary>
    public required string Source { get; init; }

    /// <summary>Opaque to engines. Each platform service reads only its own fields.</summary>
    public required JsonObject Match { get; init; }
}
