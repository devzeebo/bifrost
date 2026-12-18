using Bifrost.DelegateWorkflow.Execution;
using Bifrost.MessageBus;
using Wolverine;

namespace Bifrost.DelegateWorkflow.Commands;

public static class StartAttachedDelegateWorkflowHandler
{
    public static async Task Validate(StartAttachedDelegateWorkflowApi.Command command, IBifrostBus bus)
    {
        var ledger =
            await bus.TryGetLedger(command.WorkItemId)
            ?? throw new NotFoundException($"Work item {command.WorkItemId} not found.");

        if (!DelegateWorkItemDefaults.IsDelegateRoot(ledger.Metadata))
        {
            throw new CommandValidationException(
                $"Work item {command.WorkItemId} is not a delegate workflow root."
            );
        }
    }

    [WolverinePost("/start-attached-delegate-workflow"), EmptyResponse]
    public static async Task Handle(
        StartAttachedDelegateWorkflowApi.Command command,
        IBifrostBus bus,
        IMessageBus local
    )
    {
        await AttachedDelegateRoots.Track(bus, command.WorkItemId, command.Reason);
        await local
            .PublishAsync(new AdvanceDelegateWorkflowExecution { RootWorkItemId = command.WorkItemId })
            .ConfigureAwait(false);
    }
}
