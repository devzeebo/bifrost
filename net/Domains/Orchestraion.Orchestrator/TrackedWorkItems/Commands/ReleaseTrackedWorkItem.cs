using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Aggregate;
using Orchestraion.TrackedWorkItems.Dispatch;
using Orchestraion.TrackedWorkItems.Events;
using Orchestraion.TrackedWorkItems.Services;
using Wolverine;
using Wolverine.Marten;

namespace Orchestraion.TrackedWorkItems.Commands;

public static class ReleaseTrackedWorkItemHandler
{
    public static void Validate(ReleaseTrackedWorkItemApi.Command command, TrackedWorkItem item)
    {
        item.EnsureExpected(command.Expected);
        WorkItemLifecycle.EnsureLegal(
            DefaultWorkItemLifecycle.Definition,
            item.Status,
            WorkItemLifecycleAction.Release
        );
    }

    [WolverinePost("/release-tracked-work-item"), EmptyResponse]
    [AggregateHandler]
    public static async Task<(
        TrackedWorkItemReleased Released,
        OutgoingMessages Cascades
    )> Handle(ReleaseTrackedWorkItemApi.Command command, TrackedWorkItem item, IOrchestraionBus bus)
    {
        var actor = WorkItemLifecycleActors.ForSystem();
        var from = item.Status;
        var next = WorkItemLifecycle.Decide(
            DefaultWorkItemLifecycle.Definition,
            from,
            WorkItemLifecycleAction.Release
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
                    WorkItemLifecycleAction.Release,
                    from
                ),
            },
            bus
        );

        return (
            new TrackedWorkItemReleased { Actor = actor, Reason = command.Reason },
            [new ProcessWorkItemDispatch()]
        );
    }
}
