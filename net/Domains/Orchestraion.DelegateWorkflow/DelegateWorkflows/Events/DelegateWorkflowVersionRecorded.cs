namespace Orchestraion.DelegateWorkflow.Events;

/// <summary>A commit touching the delegate workflow directory was recorded as an unpublished version.</summary>
public sealed record DelegateWorkflowVersionRecorded
{
    public required Guid DelegateWorkflowId { get; init; }
    public required Guid VersionId { get; init; }
    public required long Sequence { get; init; }
    public required DelegateWorkflowSourceRef Source { get; init; }
    public required string CommitSha { get; init; }
    public required string Name { get; init; }
    public required string Message { get; init; }
    public required string Author { get; init; }
    public required DateTimeOffset CommittedAt { get; init; }
}
