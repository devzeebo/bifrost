using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Aggregate;
using Orchestraion.TrackedWorkItems.Events;
using Wolverine.Marten;

namespace Orchestraion.TrackedWorkItems.Commands;

public static class HideTrackedWorkItemHandler
{
    public static void Validate(HideTrackedWorkItemApi.Command command, TrackedWorkItem item)
    {
        item.EnsureExpected(command.Expected);

        if (item.Hidden)
        {
            throw new CommandValidationException(
                $"Tracked work item {command.Id} is already hidden."
            );
        }

        if (item.Status != TrackedWorkItemStatuses.Succeeded)
        {
            throw new CommandValidationException(
                $"Tracked work item {command.Id} can only be hidden when succeeded (actual '{item.Status}')."
            );
        }
    }

    [WolverinePost("/hide-tracked-work-item"), EmptyResponse]
    [AggregateHandler]
    public static TrackedWorkItemHidden Handle(
        HideTrackedWorkItemApi.Command command,
        TrackedWorkItem item
    ) =>
        new()
        {
            Actor = WorkItemLifecycleActors.ForRequester(command.Actor),
            Reason = command.Reason,
        };
}
