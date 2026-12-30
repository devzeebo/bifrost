using Orchestraion.WorkItems.Aggregate;
using Orchestraion.WorkItems.Events;
using Wolverine.Marten;

namespace Orchestraion.WorkItems.Commands;

public static class ChangeWorkItemStatusHandler
{
    public static void Validate(ChangeWorkItemStatusApi.Command command, WorkItem workItem)
    {
        if (workItem.IsDeleted)
        {
            throw new CommandValidationException("Work item is deleted.");
        }

        if (command.RequestKey is { Length: > 0 } key && workItem.HasAppliedRequestKey(key))
        {
            return;
        }

        workItem.EnsureExpected(command.Expected);
    }

    [WolverinePost("/change-work-item-status"), EmptyResponse]
    [AggregateHandler]
    public static WorkItemStatusChanged? Handle(
        ChangeWorkItemStatusApi.Command command,
        WorkItem workItem
    )
    {
        if (command.RequestKey is { Length: > 0 } key && workItem.HasAppliedRequestKey(key))
        {
            return null;
        }

        return new WorkItemStatusChanged
        {
            Status = command.Status,
            Actor = command.Actor,
            Reason = command.Reason,
            RequestKey = command.RequestKey,
        };
    }
}
