using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Workflows.Contracts;
using Wolverine;

namespace Orchestraion.DelegateWorkflow.Execution;

/// <summary>Resumes a delegate root when the sub-workflow run it scheduled ends.</summary>
public static class TrackedWorkItemTerminalHandler
{
    public static async Task Handle(
        TrackedWorkItemTerminal message,
        IOrchestraionBus bus,
        IMessageBus local
    )
    {
        var ledger = await bus.TryGetLedger(message.WorkItemId);
        if (!WorkItemInputDefaults.TryReadParentWorkItemId(ledger?.Metadata, out var parentId))
        {
            return;
        }

        var parent = await bus.TryGetLedger(parentId);
        if (!DelegateWorkItemDefaults.IsDelegateRoot(parent?.Metadata))
        {
            return;
        }

        await local
            .PublishAsync(new AdvanceDelegateWorkflowExecution { RootWorkItemId = parentId })
            .ConfigureAwait(false);
    }
}
