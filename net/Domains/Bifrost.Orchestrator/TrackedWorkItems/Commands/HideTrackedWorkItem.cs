using Bifrost.MessageBus;
using Bifrost.Orchestrator.Contracts;
using Bifrost.TrackedWorkItems.Aggregate;
using Bifrost.TrackedWorkItems.Events;
using Wolverine.Marten;

namespace Bifrost.TrackedWorkItems.Commands;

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

        if (item.Status is not (TrackedWorkItemStatuses.Succeeded or TrackedWorkItemStatuses.Failed))
        {
            throw new CommandValidationException(
                $"Tracked work item {command.Id} can only be hidden when succeeded or failed (actual '{item.Status}')."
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
