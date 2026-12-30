namespace Orchestraion.Orchestrator.Contracts;

/// <summary>Workflow-agnostic signal that a work item began a new step.</summary>
public sealed record WorkItemProgressed
{
    public required Guid WorkItemId { get; init; }

    /// <summary>Zero-based step index.</summary>
    public required int StepIndex { get; init; }
    public required string StepName { get; init; }
}
