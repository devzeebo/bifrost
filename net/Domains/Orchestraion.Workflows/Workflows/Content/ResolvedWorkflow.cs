using Orchestraion.Workflows.Contracts;

namespace Orchestraion.Workflows.Content;

/// <summary>A workflow version with its content loaded from the repository.</summary>
public sealed record ResolvedWorkflow
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required long Version { get; init; }
    public Guid? VersionId { get; init; }
    public string? CommitSha { get; init; }
    public bool IsPublished { get; init; }
    public required WorkflowSourceRef Source { get; init; }
    public required IReadOnlyList<WorkflowNode> Nodes { get; init; }
    public required IReadOnlyList<WorkflowConnection> Connections { get; init; }
}
