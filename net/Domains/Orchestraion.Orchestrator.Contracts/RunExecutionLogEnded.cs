namespace Orchestraion.Orchestrator.Contracts;

/// <summary>
/// Signals that a worker has finished streaming live logs for a run.
/// </summary>
public sealed record RunExecutionLogEnded
{
    public required Guid RunId { get; init; }
    public required Guid WorkItemId { get; init; }
    public required Guid WorkerId { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
}
