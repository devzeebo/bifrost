using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Aggregate;
using Orchestraion.TrackedWorkItems.Events;
using Marten;

namespace Orchestraion.TrackedWorkItems.Signals;

/// <summary>
/// Folds execution-domain signals into tracked work item streams. Signals for untracked or
/// already-terminal items are dropped, and repeats append nothing.
/// </summary>
public static class WorkItemSignalsHandler
{
    public static async Task Handle(WorkItemStoppedAtGate message, IDocumentSession session)
    {
        var stream = await session.Events.FetchForWriting<TrackedWorkItem>(message.WorkItemId);
        if (
            stream.Aggregate is not { IsTerminal: false } item
            || item.WaitingGateIds.Contains(message.GateNodeId)
        )
        {
            return;
        }

        stream.AppendOne(
            new TrackedWorkItemStoppedAtGate
            {
                GateNodeId = message.GateNodeId,
                GateName = message.GateName,
                StoppedAt = message.StoppedAt,
            }
        );
    }

    public static async Task Handle(WorkItemGateCleared message, IDocumentSession session)
    {
        var stream = await session.Events.FetchForWriting<TrackedWorkItem>(message.WorkItemId);
        if (stream.Aggregate is not { } item || !item.WaitingGateIds.Contains(message.GateNodeId))
        {
            return;
        }

        stream.AppendOne(new TrackedWorkItemGateCleared { GateNodeId = message.GateNodeId });
    }

    public static async Task Handle(WorkItemDescribed message, IDocumentSession session)
    {
        var stream = await session.Events.FetchForWriting<TrackedWorkItem>(message.WorkItemId);
        if (
            stream.Aggregate is not { } item
            || (item.Title == message.Title && item.Subtitle == message.Subtitle)
        )
        {
            return;
        }

        stream.AppendOne(
            new TrackedWorkItemDescribed { Title = message.Title, Subtitle = message.Subtitle }
        );
    }

    public static async Task Handle(WorkItemProgressed message, IDocumentSession session)
    {
        var stream = await session.Events.FetchForWriting<TrackedWorkItem>(message.WorkItemId);
        if (
            stream.Aggregate is not { IsTerminal: false } item
            || item.CurrentStepIndex == message.StepIndex
        )
        {
            return;
        }

        stream.AppendOne(
            new TrackedWorkItemProgressed
            {
                StepIndex = message.StepIndex,
                StepName = message.StepName,
            }
        );
    }
}
