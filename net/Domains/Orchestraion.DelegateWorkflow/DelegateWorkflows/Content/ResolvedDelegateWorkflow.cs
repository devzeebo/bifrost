namespace Orchestraion.DelegateWorkflow.Content;

/// <summary>A delegate workflow version with its content loaded from the repository.</summary>
public sealed record ResolvedDelegateWorkflow
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required long Version { get; init; }
    public Guid? VersionId { get; init; }
    public string? CommitSha { get; init; }
    public bool IsPublished { get; init; }
    public required DelegateWorkflowSourceRef Source { get; init; }
    public required IReadOnlyList<DelegateWorkflowNode> Nodes { get; init; }
    public required IReadOnlyList<DelegateWorkflowConnection> Connections { get; init; }
}
