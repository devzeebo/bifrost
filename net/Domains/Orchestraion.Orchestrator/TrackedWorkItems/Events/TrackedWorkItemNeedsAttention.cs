namespace Orchestraion.TrackedWorkItems.Events;

public sealed record TrackedWorkItemNeedsAttention
{
    public required string Actor { get; init; }
    public required string Reason { get; init; }
}
