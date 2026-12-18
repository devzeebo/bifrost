using Bifrost.Orchestrator.Contracts;
using Bifrost.TrackedWorkItems.Events;
using JasperFx.Events;
using Marten.Events.Aggregation;

namespace Bifrost.TrackedWorkItems.Projections;

public class TrackedWorkItemView : SingleStreamProjection<TrackedWorkItemView.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public required string Status { get; init; }
        public Guid? HolderId { get; init; }
        public Guid? ClaimedRunId { get; init; }
        public int HoldCount { get; init; }
        // Null = pre-upgrade doc (dispatch); false = attached root (skip).
        public bool? ScheduleDispatch { get; init; }
        // Null = top-level / pre-upgrade; set = node execution of that root.
        public Guid? RootWorkItemId { get; init; }
        public DateTimeOffset? CompletedAt { get; init; }
        public bool Hidden { get; init; }
    }

    public Model Create(TrackedWorkItemCreated e) =>
        new()
        {
            Id = e.Id,
            Status = TrackedWorkItemStatuses.Normalize(e.Status),
            HolderId = null,
            HoldCount = 0,
            ScheduleDispatch = e.ScheduleDispatch,
            RootWorkItemId = e.RootWorkItemId,
            CompletedAt = null,
        };

    public Model Apply(TrackedWorkItemClaimed e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Claimed,
            HolderId = e.WorkerId,
            ClaimedRunId = e.RunId,
        };

    public Model Apply(TrackedWorkItemStarted _, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Running,
        };

    public Model Apply(TrackedWorkItemExecuting _, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Executing,
            HolderId = null,
            ClaimedRunId = null,
        };

    public Model Apply(TrackedWorkItemNeedsAttention _, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.NeedsAttention,
            HoldCount = view.HoldCount + 1,
        };

    public Model Apply(TrackedWorkItemResumed _, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Running,
        };

    public Model Apply(IEvent<TrackedWorkItemSucceeded> e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Succeeded,
            HolderId = null,
            ClaimedRunId = null,
            CompletedAt = e.Timestamp,
        };

    public Model Apply(IEvent<TrackedWorkItemFailed> e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Failed,
            HolderId = null,
            ClaimedRunId = null,
            CompletedAt = e.Timestamp,
        };

    public Model Apply(TrackedWorkItemReleased _, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Pending,
            HolderId = null,
            ClaimedRunId = null,
            CompletedAt = null,
        };

    public Model Apply(IEvent<TrackedWorkItemCanceled> e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Canceled,
            HolderId = null,
            ClaimedRunId = null,
            CompletedAt = e.Timestamp,
        };

    public Model Apply(TrackedWorkItemHidden _, Model view) =>
        view with
        {
            Hidden = true,
        };
}
