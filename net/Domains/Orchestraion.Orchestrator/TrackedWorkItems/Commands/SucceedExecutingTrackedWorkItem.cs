using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Aggregate;
using Orchestraion.TrackedWorkItems.Events;
using Orchestraion.TrackedWorkItems.Services;
using Wolverine;
using Wolverine.Marten;

namespace Orchestraion.TrackedWorkItems.Commands;

public static class SucceedExecutingTrackedWorkItemHandler
{
    public static void Validate(
        SucceedExecutingTrackedWorkItemApi.Command command,
        TrackedWorkItem item
    )
    {
        if (command.Actor != WorkItemLifecycleActors.Orchestrator)
        {
            throw new CommandValidationException(
                "Only the orchestrator actor may succeed an executing work item."
            );
        }

        item.EnsureExpected(command.Expected);
        if (TrackedWorkItemStatuses.Normalize(item.Status) != TrackedWorkItemStatuses.Executing)
        {
            throw new CommandValidationException(
                $"Cannot succeed executing work item from status '{item.Status}'."
            );
        }

        WorkItemLifecycle.EnsureLegal(
            DefaultWorkItemLifecycle.Definition,
            item.Status,
            WorkItemLifecycleAction.Succeed
        );
    }

    [WolverinePost("/succeed-executing-tracked-work-item"), EmptyResponse]
    [AggregateHandler]
    public static async Task<(TrackedWorkItemSucceeded Succeeded, OutgoingMessages Cascades)> Handle(
        SucceedExecutingTrackedWorkItemApi.Command command,
        TrackedWorkItem item,
        IOrchestraionBus bus
    )
    {
        var actor = WorkItemLifecycleActors.Orchestrator;
        var from = item.Status;
        var next = WorkItemLifecycle.Decide(
            DefaultWorkItemLifecycle.Definition,
            from,
            WorkItemLifecycleAction.Succeed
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
                    WorkItemLifecycleAction.Succeed,
                    from
                ),
            },
            bus
        );

        return (
            new TrackedWorkItemSucceeded { Actor = actor, Reason = command.Reason },
            [
                new TrackedWorkItemTerminal
                {
                    WorkItemId = command.Id,
                    Status = next,
                    Reason = command.Reason,
                },
            ]
        );
    }
}
