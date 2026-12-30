namespace Orchestraion.Orchestrator.Contracts;

/// <summary>
/// Workflow-agnostic signal that a work item is stopped at a gate waiting on an external decision.
/// Published by any execution domain; the Orchestrator tracks it for operators.
/// </summary>
public sealed record WorkItemStoppedAtGate
{
    public required Guid WorkItemId { get; init; }
    public required Guid GateNodeId { get; init; }
    public required string GateName { get; init; }
    public required DateTimeOffset StoppedAt { get; init; }
}
