using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.Workflows.Contracts;
using Orchestraion.WorkItems.Contracts;
using Wolverine;

namespace Orchestraion.Workflows.Execution;

public static class TrackedWorkItemTerminalHandler
{
    public static async Task Handle(
        TrackedWorkItemTerminal message,
        IOrchestraionBus bus,
        IMessageBus local
    )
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

        if (
            WorkItemInputDefaults.TryReadRootWorkItemId(ledger.Metadata, out var rootWorkItemId)
        )
        {
            await local
                .PublishAsync(new AdvanceWorkflowExecution { RootWorkItemId = rootWorkItemId })
                .ConfigureAwait(false);
        }
    }
}
