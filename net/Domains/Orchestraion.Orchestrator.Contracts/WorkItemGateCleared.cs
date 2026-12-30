namespace Orchestraion.Orchestrator.Contracts;

/// <summary>Workflow-agnostic signal that a gate a work item was stopped at has opened.</summary>
public sealed record WorkItemGateCleared
{
    public required Guid WorkItemId { get; init; }
    public required Guid GateNodeId { get; init; }
}
