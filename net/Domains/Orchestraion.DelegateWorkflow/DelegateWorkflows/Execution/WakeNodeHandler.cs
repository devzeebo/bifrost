using Orchestraion.DelegateWorkflow.Contracts;
using Orchestraion.MessageBus;
using Orchestraion.Wake.Contracts;
using Wolverine;

namespace Orchestraion.DelegateWorkflow.Execution;

/// <summary>Re-runs a waiting delegate gate when a platform service wakes that node.</summary>
public static class WakeNodeHandler
{
    public static async Task Handle(WakeNode message, IOrchestraionBus bus, IMessageBus local)
    {
        var ledger = await bus.TryGetLedger(message.WorkItemId);
        if (!DelegateWorkItemDefaults.IsDelegateRoot(ledger?.Metadata))
        {
            return;
        }

        var state = DelegateExecutionState.TryRead(ledger!.Metadata);
        if (
            state is not { ActiveKind: DelegateExecutionState.Kinds.Gate, ActiveNodeId: { } nodeId }
            || nodeId != message.NodeId
        )
        {
            return;
        }

        await local
            .PublishAsync(new AdvanceDelegateWorkflowExecution { RootWorkItemId = message.WorkItemId })
            .ConfigureAwait(false);
    }
}
