using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Aggregate;
using Orchestraion.TrackedWorkItems.Dispatch;
using Orchestraion.TrackedWorkItems.Events;
using Orchestraion.TrackedWorkItems.Services;
using Orchestraion.WorkerNodes.Projections;
using Marten;
using Wolverine;
using Wolverine.Marten;

namespace Orchestraion.TrackedWorkItems.Commands;

public static class ClaimTrackedWorkItemHandler
{
    public static async Task Validate(
        ClaimTrackedWorkItemApi.Command command,
        TrackedWorkItem item,
        IQuerySession session
    )
    {
        if (command.WorkerId == Guid.Empty)
        {
            throw new CommandValidationException("WorkerId is required.");
        }

        if (await session.LoadAsync<WorkerNodeView.Model>(command.WorkerId) is null)
        {
            throw new CommandValidationException(
                $"Worker {command.WorkerId} is not registered."
            );
        }

        item.EnsureExpected(command.Expected);
        WorkItemLifecycle.EnsureLegal(
            DefaultWorkItemLifecycle.Definition,
            item.Status,
            WorkItemLifecycleAction.Claim
        );
    }

    [WolverinePost("/claim-tracked-work-item"), EmptyResponse]
    [AggregateHandler]
    public static async Task<(TrackedWorkItemClaimed Claimed, OutgoingMessages Cascades)> Handle(
        ClaimTrackedWorkItemApi.Command command,
        TrackedWorkItem item,
        IOrchestraionBus bus
    )
    {
        var actor = WorkItemLifecycleActors.ForSystem();
        var from = item.Status;
        var next = WorkItemLifecycle.Decide(
            DefaultWorkItemLifecycle.Definition,
            from,
            WorkItemLifecycleAction.Claim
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
                    WorkItemLifecycleAction.Claim,
                    from
                ),
            },
            bus
        );

        var runId = Guid.NewGuid();
        // Both ClaimTrackedWorkItem and CreateRun cascade DeliverClaimedWork; whichever event
        // commits second sees both projections and delivers the handoff regardless of order.
        var cascades = new OutgoingMessages
        {
            new CreateRunApi.Command
            {
                Id = runId,
                WorkItemId = command.Id,
                Actor = actor,
                Reason = command.Reason,
            },
            new DeliverClaimedWork
            {
                WorkItemId = command.Id,
                WorkerId = command.WorkerId,
                RunId = runId,
            },
        };

        return (
            new TrackedWorkItemClaimed
            {
                WorkerId = command.WorkerId,
                RunId = runId,
                Actor = actor,
                Reason = command.Reason,
            },
            cascades
        );
    }
}
