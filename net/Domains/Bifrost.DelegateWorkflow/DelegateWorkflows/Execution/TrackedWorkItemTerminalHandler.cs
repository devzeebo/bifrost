using Bifrost.MessageBus;
using Bifrost.Orchestrator.Contracts;
using Bifrost.Workflows.Contracts;
using Wolverine;

namespace Bifrost.DelegateWorkflow.Execution;

/// <summary>Resumes a delegate root when the sub-workflow run it scheduled ends.</summary>
public static class TrackedWorkItemTerminalHandler
{
    public static async Task Handle(
        TrackedWorkItemTerminal message,
        IBifrostBus bus,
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
