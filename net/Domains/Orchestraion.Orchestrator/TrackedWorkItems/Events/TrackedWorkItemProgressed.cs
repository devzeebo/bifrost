namespace Orchestraion.TrackedWorkItems.Events;

public sealed record TrackedWorkItemProgressed
{
    public required int StepIndex { get; init; }
    public required string StepName { get; init; }
}
