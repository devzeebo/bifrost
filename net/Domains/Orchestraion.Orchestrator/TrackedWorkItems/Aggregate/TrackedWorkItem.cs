using System.Text.Json.Nodes;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Events;

namespace Orchestraion.TrackedWorkItems.Aggregate;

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
    public string? Title { get; set; }
    public string? Subtitle { get; set; }
    public int? CurrentStepIndex { get; set; }
    public HashSet<Guid> WaitingGateIds { get; set; } = [];

    public bool IsTerminal =>
        Status
            is TrackedWorkItemStatuses.Succeeded
                or TrackedWorkItemStatuses.Failed
                or TrackedWorkItemStatuses.Canceled;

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
        EndExecution();
    }

    public void Apply(TrackedWorkItemFailed _)
    {
        Status = TrackedWorkItemStatuses.Failed;
        HolderId = null;
        ClaimedRunId = null;
        EndExecution();
    }

    public void Apply(TrackedWorkItemReleased _)
    {
        Status = TrackedWorkItemStatuses.Pending;
        HolderId = null;
        ClaimedRunId = null;
        WaitingGateIds.Clear();
    }

    public void Apply(TrackedWorkItemCanceled _)
    {
        Status = TrackedWorkItemStatuses.Canceled;
        HolderId = null;
        ClaimedRunId = null;
        EndExecution();
    }

    public void Apply(TrackedWorkItemHidden _) => Hidden = true;

    public void Apply(TrackedWorkItemDescribed e)
    {
        Title = e.Title;
        Subtitle = e.Subtitle;
    }

    public void Apply(TrackedWorkItemProgressed e) => CurrentStepIndex = e.StepIndex;

    public void Apply(TrackedWorkItemStoppedAtGate e) => WaitingGateIds.Add(e.GateNodeId);

    public void Apply(TrackedWorkItemGateCleared e) => WaitingGateIds.Remove(e.GateNodeId);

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

    void EndExecution()
    {
        WaitingGateIds.Clear();
        CurrentStepIndex = null;
    }
}
