namespace Orchestraion.Orchestrator.Contracts;

/// <summary>A gate a tracked work item (or one of its direct children) is stopped at.</summary>
public sealed record TrackedWorkItemWaitingGate
{
    /// <summary>The work item that owns the gate; differs from the listed item for a gated child.</summary>
    public required Guid WorkItemId { get; init; }
    public string? WorkItemTitle { get; init; }
    public required Guid GateNodeId { get; init; }
    public required string GateName { get; init; }
    public required DateTimeOffset StoppedAt { get; init; }
}
