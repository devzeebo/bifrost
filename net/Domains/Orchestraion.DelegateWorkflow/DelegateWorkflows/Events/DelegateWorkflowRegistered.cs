namespace Orchestraion.DelegateWorkflow.Events;

/// <summary>A repo-backed delegate workflow was registered. The content lives in <see cref="Source"/>.</summary>
public sealed record DelegateWorkflowRegistered
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required DelegateWorkflowSourceRef Source { get; init; }
}
