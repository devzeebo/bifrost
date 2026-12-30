namespace Orchestraion.TrackedWorkItems.Dispatch;

/// <summary>
/// Handoff attempt checked whenever either leg of a claim (<c>TrackedWorkItemClaimed</c> or
/// <c>RunCreated</c>) commits, so whichever arrives second completes the delivery.
/// </summary>
public sealed record DeliverClaimedWork
{
    public required Guid WorkItemId { get; init; }
    public Guid? WorkerId { get; init; }
    public required Guid RunId { get; init; }
}
