namespace Orchestraion.TrackedWorkItems.Events;

public sealed record TrackedWorkItemClaimed
{
    public required Guid WorkerId { get; init; }
    public Guid? RunId { get; init; }
    public required string Actor { get; init; }
    public required string Reason { get; init; }
}
