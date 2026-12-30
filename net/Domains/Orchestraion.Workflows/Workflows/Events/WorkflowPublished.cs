namespace Orchestraion.Workflows.Events;

public sealed record WorkflowPublished
{
    public required Guid VersionId { get; init; }
    public required long Sequence { get; init; }
    public Guid? PreviousVersionId { get; init; }
}
