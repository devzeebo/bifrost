using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Wolverine;

namespace Orchestraion.DelegateWorkflow.Execution;

public static class CancelAttachedDelegateWorkflowRootHandler
{
    [WolverinePost("/cancel-attached-delegate-workflow-root"), EmptyResponse]
    public static async Task Handle(
        CancelAttachedDelegateWorkflowRootApi.Command command,
        IMessageBus local
    )
    {
        await local
            .PublishAsync(
                new CancelAttachedDelegateWorkflowRoot
                {
                    RootWorkItemId = command.RootWorkItemId,
                    Actor = command.Actor,
                    Reason = command.Reason,
                }
            )
            .ConfigureAwait(false);
    }

    public static async Task Handle(CancelAttachedDelegateWorkflowRoot message, IOrchestraionBus bus)
    {
        var root = await bus.TryGetTracked(message.RootWorkItemId);
        if (root?.Status != TrackedWorkItemStatuses.Executing)
        {
            return;
        }

        var ledger = await bus.TryGetLedger(message.RootWorkItemId);
        if (DelegateExecutionState.TryRead(ledger?.Metadata)?.ActiveSubWorkItemId is { } subId)
        {
            var sub = await bus.TryGetTracked(subId);
            if (sub is not null && !DelegateRootLifecycle.IsTerminal(sub.Status))
            {
                try
                {
                    await bus.Request<CancelTrackedWorkItemApi.Command, Unit>(
                        new CancelTrackedWorkItemApi.Command
                        {
                            Id = subId,
                            Actor = message.Actor,
                            Reason = "delegate workflow canceled",
                        }
                    );
                }
                catch (BusException)
                {
                    // The sub-workflow may have ended on its own while we were canceling it.
                    if (
                        await bus.TryGetTracked(subId) is not { } latest
                        || !DelegateRootLifecycle.IsTerminal(latest.Status)
                    )
                    {
                        throw;
                    }
                }
            }
        }

        await bus.CancelRootIfExecuting(message.RootWorkItemId, message.Actor, message.Reason);
    }
}
