using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Aggregate;
using Orchestraion.TrackedWorkItems.Events;
using Orchestraion.TrackedWorkItems.Services;
using Marten;
using Wolverine.Marten;

namespace Orchestraion.TrackedWorkItems.Commands;

public static class HoldTrackedWorkItemHandler
{
    public static async Task Validate(
        HoldTrackedWorkItemApi.Command command,
        TrackedWorkItem item,
        IQuerySession session
    )
    {
        TrackedWorkItemSpeakers.EnsureHolder(item, command.Actor);
        await TrackedWorkItemSpeakers.EnsureRunForItem(
            command.RunId,
            command.Id,
            session,
            requireOpen: true
        );
        item.EnsureExpected(command.Expected);
        WorkItemLifecycle.EnsureLegal(
            DefaultWorkItemLifecycle.Definition,
            item.Status,
            WorkItemLifecycleAction.Hold
        );
    }

    [WolverinePost("/hold-tracked-work-item"), EmptyResponse]
    [AggregateHandler]
    public static async Task<TrackedWorkItemNeedsAttention> Handle(
        HoldTrackedWorkItemApi.Command command,
        TrackedWorkItem item,
        IOrchestraionBus bus
    )
    {
        var actor = command.Actor;
        var from = item.Status;
        var next = WorkItemLifecycle.Decide(
            DefaultWorkItemLifecycle.Definition,
            from,
            WorkItemLifecycleAction.Hold
        );

        await MirrorWorkItemStatusHandler.Handle(
            new MirrorWorkItemStatusHandler.Message
            {
                Id = command.Id,
                Status = next,
                Actor = actor,
                Reason = command.Reason,
                ExpectedStatus = from,
                RequestKey = MirrorRequestKeys.For(
                    command.Id,
                    WorkItemLifecycleAction.Hold,
                    from,
                    command.RunId,
                    item.HoldCount + 1
                ),
            },
            bus
        );

        return new TrackedWorkItemNeedsAttention { Actor = actor, Reason = command.Reason };
    }
}
