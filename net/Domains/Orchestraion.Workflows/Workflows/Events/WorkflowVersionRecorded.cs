using Orchestraion.Workflows.Contracts;

namespace Orchestraion.Workflows.Events;

/// <summary>A commit touching the workflow directory was recorded as a (unpublished) version.</summary>
public sealed record WorkflowVersionRecorded
{
    public required Guid WorkflowId { get; init; }
    public required Guid VersionId { get; init; }
    public required long Sequence { get; init; }
    public required WorkflowSourceRef Source { get; init; }
    public required string CommitSha { get; init; }
    public required string Name { get; init; }
    public required string Message { get; init; }
    public required string Author { get; init; }
    public required DateTimeOffset CommittedAt { get; init; }
}
