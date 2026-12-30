namespace Orchestraion.TrackedWorkItems.Events;

public sealed record TrackedWorkItemStoppedAtGate
{
    public required Guid GateNodeId { get; init; }
    public required string GateName { get; init; }
    public required DateTimeOffset StoppedAt { get; init; }
}
