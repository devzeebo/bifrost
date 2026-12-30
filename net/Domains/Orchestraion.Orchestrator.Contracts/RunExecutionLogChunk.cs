namespace Orchestraion.Orchestrator.Contracts;

/// <summary>
/// Live log fragment from a worker-held run. Fan-out event (no <c>BusAddress</c>).
/// </summary>
public sealed record RunExecutionLogChunk
{
    public required Guid RunId { get; init; }
    public required Guid WorkItemId { get; init; }
    public required Guid WorkerId { get; init; }

    /// <summary>One of <c>stdout</c>, <c>stderr</c>, or <c>transcript</c>.</summary>
    public required string Stream { get; init; }

    public required long Sequence { get; init; }
    public required string Text { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
    public bool Backlog { get; init; }
}
