namespace Orchestraion.Wake.Contracts;

/// <summary>
/// Wakes a waiting gate. Engines re-run that gate when this work item is still
/// waiting on <see cref="NodeId"/>, and ignore the message otherwise.
/// </summary>
public sealed record WakeNode
{
    public required Guid WorkItemId { get; init; }
    public required Guid NodeId { get; init; }
}
