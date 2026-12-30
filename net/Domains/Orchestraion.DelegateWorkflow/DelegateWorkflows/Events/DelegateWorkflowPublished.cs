namespace Orchestraion.DelegateWorkflow.Events;

public sealed record DelegateWorkflowPublished
{
    public required Guid VersionId { get; init; }
    public required long Sequence { get; init; }
    public Guid? PreviousVersionId { get; init; }
}
