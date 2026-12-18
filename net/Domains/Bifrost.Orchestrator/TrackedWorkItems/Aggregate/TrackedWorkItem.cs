using System.Text.Json.Nodes;
using Bifrost.Orchestrator.Contracts;
using Bifrost.TrackedWorkItems.Events;

namespace Bifrost.TrackedWorkItems.Aggregate;

public class TrackedWorkItem
{
    public Guid Id { get; set; }
    public string Status { get; set; } = TrackedWorkItemStatuses.Pending;
    public Guid? HolderId { get; set; }
    public Guid? ClaimedRunId { get; set; }
    public int HoldCount { get; set; }
    public bool ScheduleDispatch { get; set; } = true;
    public Guid? RootWorkItemId { get; set; }
    public bool Hidden { get; set; }

    public void Apply(TrackedWorkItemCreated e)
    {
        Id = e.Id;
        Status = TrackedWorkItemStatuses.Normalize(e.Status);
        HolderId = null;
        ClaimedRunId = null;
        HoldCount = 0;
        ScheduleDispatch = e.ScheduleDispatch;
        RootWorkItemId = e.RootWorkItemId;
    }

    public void Apply(TrackedWorkItemClaimed e)
    {
        Status = TrackedWorkItemStatuses.Claimed;
        HolderId = e.WorkerId;
        ClaimedRunId = e.RunId;
    }

    public void Apply(TrackedWorkItemStarted _) => Status = TrackedWorkItemStatuses.Running;

    public void Apply(TrackedWorkItemExecuting _)
    {
        Status = TrackedWorkItemStatuses.Executing;
        HolderId = null;
        ClaimedRunId = null;
    }

    public void Apply(TrackedWorkItemNeedsAttention _)
    {
        Status = TrackedWorkItemStatuses.NeedsAttention;
        HoldCount++;
    }

    public void Apply(TrackedWorkItemResumed _) => Status = TrackedWorkItemStatuses.Running;

    public void Apply(TrackedWorkItemSucceeded _)
    {
        Status = TrackedWorkItemStatuses.Succeeded;
        HolderId = null;
        ClaimedRunId = null;
    }

    public void Apply(TrackedWorkItemFailed _)
    {
        Status = TrackedWorkItemStatuses.Failed;
        HolderId = null;
        ClaimedRunId = null;
    }

    public void Apply(TrackedWorkItemReleased _)
    {
        Status = TrackedWorkItemStatuses.Pending;
        HolderId = null;
        ClaimedRunId = null;
    }

    public void Apply(TrackedWorkItemCanceled _)
    {
        Status = TrackedWorkItemStatuses.Canceled;
        HolderId = null;
        ClaimedRunId = null;
    }

    public void Apply(TrackedWorkItemHidden _) => Hidden = true;

    public void EnsureExpected(JsonObject? expected)
    {
        if (expected is null || expected.Count == 0)
        {
            return;
        }

        var state = new JsonObject { ["status"] = Status };
        if (!state.MatchesPartial(expected))
        {
            var expectedStatus = expected["status"]?.GetValue<string>();
            throw new CommandValidationException(
                expectedStatus is null
                    ? "Tracked work item no longer matches the expected state."
                    : $"Tracked work item no longer matches the expected state (expected status '{expectedStatus}', actual '{Status}')."
            );
        }
    }
}
