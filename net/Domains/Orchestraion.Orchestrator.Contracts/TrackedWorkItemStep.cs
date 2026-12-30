namespace Orchestraion.Orchestrator.Contracts;

public sealed record TrackedWorkItemStep
{
    /// <summary>Zero-based step index.</summary>
    public required int Index { get; init; }
    public required string Name { get; init; }
}
