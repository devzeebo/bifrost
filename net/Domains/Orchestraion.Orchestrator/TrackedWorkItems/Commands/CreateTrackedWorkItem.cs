using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Aggregate;
using Orchestraion.TrackedWorkItems.Dispatch;
using Orchestraion.TrackedWorkItems.Events;
using Orchestraion.TrackedWorkItems.Projections;
using Orchestraion.TrackedWorkItems.Services;
using Orchestraion.Workflows.Contracts;
using Orchestraion.WorkItems.Contracts;
using Marten;
using Wolverine;

namespace Orchestraion.TrackedWorkItems.Commands;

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
        IOrchestraionBus bus,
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
