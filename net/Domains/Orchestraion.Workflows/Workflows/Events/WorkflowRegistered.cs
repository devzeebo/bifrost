using Orchestraion.Workflows.Contracts;

namespace Orchestraion.Workflows.Events;

/// <summary>A repo-backed workflow was registered. The content lives in <see cref="Source"/>.</summary>
public sealed record WorkflowRegistered
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required WorkflowSourceRef Source { get; init; }
}
