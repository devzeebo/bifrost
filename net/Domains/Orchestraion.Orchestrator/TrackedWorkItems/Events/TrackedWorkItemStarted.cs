namespace Orchestraion.TrackedWorkItems.Events;

public sealed record TrackedWorkItemStarted
{
    public required string Actor { get; init; }
    public required string Reason { get; init; }
}
