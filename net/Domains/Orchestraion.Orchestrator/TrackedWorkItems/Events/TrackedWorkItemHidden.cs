namespace Orchestraion.TrackedWorkItems.Events;

public sealed record TrackedWorkItemHidden
{
    public required string Actor { get; init; }
    public required string Reason { get; init; }
}
