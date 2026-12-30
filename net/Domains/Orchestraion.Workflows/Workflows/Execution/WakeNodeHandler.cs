using Orchestraion.MessageBus;
using Orchestraion.Rpc;
using Orchestraion.Wake.Contracts;
using Orchestraion.WorkItems.Contracts;
using Wolverine;

namespace Orchestraion.Workflows.Execution;

/// <summary>Re-runs a waiting workflow gate when a platform service wakes that node.</summary>
public static class WakeNodeHandler
{
    public static async Task Handle(WakeNode message, IOrchestraionBus bus, IMessageBus local)
    {
        GetWorkItemApi.Response ledger;
        try
        {
            ledger = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
                new GetWorkItemApi.Query { Id = message.WorkItemId }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            return;
        }

        var inlineState = InlineExecutionState.Read(ledger.Metadata);
        if (!inlineState.WaitingGateIds.Contains(message.NodeId))
        {
            return;
        }

        await local
            .PublishAsync(new AdvanceWorkflowExecution { RootWorkItemId = message.WorkItemId })
            .ConfigureAwait(false);
    }
}
