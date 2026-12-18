using Bifrost.MessageBus;
using Bifrost.Orchestrator.Contracts;
using Bifrost.TrackedWorkItems.Aggregate;
using Bifrost.TrackedWorkItems.Dispatch;
using Bifrost.TrackedWorkItems.Events;
using Bifrost.TrackedWorkItems.Projections;
using Bifrost.TrackedWorkItems.Services;
using Bifrost.Workflows.Contracts;
using Bifrost.WorkItems.Contracts;
using Marten;
using Wolverine;

namespace Bifrost.TrackedWorkItems.Commands;

public static class CreateTrackedWorkItemHandler
{
    public static Task Validate(
        CreateTrackedWorkItemApi.Command command,
        IQuerySession _session
    )
    {
        if (command.Expected is { Count: > 0 })
        {
            throw new CommandValidationException(
                "Create tracked work item does not accept an expected state."
            );
        }

        return Task.CompletedTask;
    }

    [WolverinePost("/create-tracked-work-item"), EmptyResponse]
    public static async Task<OutgoingMessages?> Handle(
        CreateTrackedWorkItemApi.Command command,
        IBifrostBus bus,
        IDocumentSession session
    )
    {
        if (await session.LoadAsync<TrackedWorkItemView.Model>(command.Id) is not null)
        {
            return null;
        }

        // Classify before mirror/stream so a ledger get failure leaves no partial create.
        var ledger = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
            new GetWorkItemApi.Query { Id = command.Id }
        );
        Guid? rootWorkItemId =
            WorkItemInputDefaults.TryReadRootWorkItemId(ledger.Metadata, out var parsedRoot)
                ? parsedRoot
            : WorkItemInputDefaults.TryReadParentWorkItemId(ledger.Metadata, out var parsedParent)
                ? parsedParent
            : null;

        var actor = WorkItemLifecycleActors.ForSystem();
        var status = DefaultWorkItemLifecycle.Definition.InitialStatus;

        await MirrorWorkItemStatusHandler.Handle(
            new MirrorWorkItemStatusHandler.Message
            {
                Id = command.Id,
                Status = status,
                Actor = actor,
                Reason = command.Reason,
                ExpectedStatus = status,
                RequestKey = MirrorRequestKeys.ForCreate(command.Id, status),
            },
            bus
        );

        session.Events.StartStream<TrackedWorkItem>(
            command.Id,
            new TrackedWorkItemCreated
            {
                Id = command.Id,
                Status = status,
                Actor = actor,
                Reason = command.Reason,
                ScheduleDispatch = command.ScheduleDispatch,
                RootWorkItemId = rootWorkItemId,
            }
        );

        if (!command.ScheduleDispatch)
        {
            return null;
        }

        return [new ProcessWorkItemDispatch()];
    }
}
