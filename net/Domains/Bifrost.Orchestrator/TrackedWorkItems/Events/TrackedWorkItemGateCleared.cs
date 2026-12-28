namespace Bifrost.TrackedWorkItems.Events;

public sealed record TrackedWorkItemGateCleared
{
    public required Guid GateNodeId { get; init; }
}
