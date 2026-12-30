using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Events;
using JasperFx.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.TrackedWorkItems.Projections;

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
        public string? Title { get; init; }
        public string? Subtitle { get; init; }
        public DateTimeOffset? StatusChangedAt { get; init; }
        public TrackedWorkItemStep? CurrentStep { get; init; }
        public IReadOnlyList<WaitingGate> WaitingGates { get; init; } = [];
    }

    public sealed record WaitingGate
    {
        public required Guid GateNodeId { get; init; }
        public required string GateName { get; init; }
        public required DateTimeOffset StoppedAt { get; init; }
    }

    public Model Create(IEvent<TrackedWorkItemCreated> e) =>
        new()
        {
            Id = e.Data.Id,
            Status = TrackedWorkItemStatuses.Normalize(e.Data.Status),
            HolderId = null,
            HoldCount = 0,
            ScheduleDispatch = e.Data.ScheduleDispatch,
            RootWorkItemId = e.Data.RootWorkItemId,
            CompletedAt = null,
            StatusChangedAt = e.Timestamp,
        };

    public Model Apply(IEvent<TrackedWorkItemClaimed> e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Claimed,
            HolderId = e.Data.WorkerId,
            ClaimedRunId = e.Data.RunId,
            StatusChangedAt = e.Timestamp,
        };

    public Model Apply(IEvent<TrackedWorkItemStarted> e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Running,
            StatusChangedAt = e.Timestamp,
        };

    public Model Apply(IEvent<TrackedWorkItemExecuting> e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Executing,
            HolderId = null,
            ClaimedRunId = null,
            StatusChangedAt = e.Timestamp,
        };

    public Model Apply(IEvent<TrackedWorkItemNeedsAttention> e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.NeedsAttention,
            HoldCount = view.HoldCount + 1,
            StatusChangedAt = e.Timestamp,
        };

    public Model Apply(IEvent<TrackedWorkItemResumed> e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Running,
            StatusChangedAt = e.Timestamp,
        };

    public Model Apply(IEvent<TrackedWorkItemSucceeded> e, Model view) =>
        Ended(view, e.Timestamp) with { Status = TrackedWorkItemStatuses.Succeeded };

    public Model Apply(IEvent<TrackedWorkItemFailed> e, Model view) =>
        Ended(view, e.Timestamp) with { Status = TrackedWorkItemStatuses.Failed };

    public Model Apply(IEvent<TrackedWorkItemReleased> e, Model view) =>
        view with
        {
            Status = TrackedWorkItemStatuses.Pending,
            HolderId = null,
            ClaimedRunId = null,
            CompletedAt = null,
            StatusChangedAt = e.Timestamp,
            WaitingGates = [],
        };

    public Model Apply(IEvent<TrackedWorkItemCanceled> e, Model view) =>
        Ended(view, e.Timestamp) with { Status = TrackedWorkItemStatuses.Canceled };

    public Model Apply(TrackedWorkItemHidden _, Model view) =>
        view with
        {
            Hidden = true,
        };

    public Model Apply(TrackedWorkItemDescribed e, Model view) =>
        view with
        {
            Title = e.Title,
            Subtitle = e.Subtitle,
        };

    public Model Apply(TrackedWorkItemProgressed e, Model view) =>
        view with
        {
            CurrentStep = new TrackedWorkItemStep { Index = e.StepIndex, Name = e.StepName },
        };

    public Model Apply(TrackedWorkItemStoppedAtGate e, Model view) =>
        view with
        {
            WaitingGates =
            [
                .. view.WaitingGates.Where(g => g.GateNodeId != e.GateNodeId),
                new WaitingGate
                {
                    GateNodeId = e.GateNodeId,
                    GateName = e.GateName,
                    StoppedAt = e.StoppedAt,
                },
            ],
        };

    public Model Apply(TrackedWorkItemGateCleared e, Model view) =>
        view with
        {
            WaitingGates = [.. view.WaitingGates.Where(g => g.GateNodeId != e.GateNodeId)],
        };

    static Model Ended(Model view, DateTimeOffset at) =>
        view with
        {
            HolderId = null,
            ClaimedRunId = null,
            CompletedAt = at,
            StatusChangedAt = at,
            CurrentStep = null,
            WaitingGates = [],
        };
}
