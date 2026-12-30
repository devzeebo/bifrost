namespace Orchestraion.TrackedWorkItems.Events;

public sealed record TrackedWorkItemCreated
{
    public required Guid Id { get; init; }
    public required string Status { get; init; }
    public required string Actor { get; init; }
    public required string Reason { get; init; }

    /// <summary>
    /// When false, ProcessWorkItemDispatch must not claim this item while Pending.
    /// Sticky for the stream lifetime (default true keeps older events dispatchable).
    /// </summary>
    public bool ScheduleDispatch { get; init; } = true;

    /// <summary>
    /// When set, this tracked item is a node execution of an attached workflow root
    /// and must not appear on the top-level work-items board.
    /// </summary>
    public Guid? RootWorkItemId { get; init; }
}
