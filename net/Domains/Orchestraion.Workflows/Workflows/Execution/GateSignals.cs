using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;

namespace Orchestraion.Workflows.Execution;

/// <summary>Turns a change in waiting gates during one advance into operator signals.</summary>
public static class GateSignals
{
    public sealed record Changes
    {
        public required IReadOnlyList<WorkItemStoppedAtGate> Stopped { get; init; }
        public required IReadOnlyList<WorkItemGateCleared> Cleared { get; init; }
    }

    public static Changes Diff(
        Guid workItemId,
        WorkflowSnapshot snapshot,
        IReadOnlySet<Guid> before,
        IReadOnlySet<Guid> after,
        DateTimeOffset at
    ) =>
        new()
        {
            Stopped =
            [
                .. after
                    .Where(id => !before.Contains(id))
                    .Select(id => new WorkItemStoppedAtGate
                    {
                        WorkItemId = workItemId,
                        GateNodeId = id,
                        GateName = snapshot.Nodes.FirstOrDefault(n => n.Id == id)?.Name ?? "Gate",
                        StoppedAt = at,
                    }),
            ],
            Cleared =
            [
                .. before
                    .Where(id => !after.Contains(id))
                    .Select(id => new WorkItemGateCleared { WorkItemId = workItemId, GateNodeId = id }),
            ],
        };

    public static async Task Publish(IOrchestraionBus bus, Changes changes)
    {
        foreach (var cleared in changes.Cleared)
        {
            await bus.Publish(cleared).ConfigureAwait(false);
        }

        foreach (var stopped in changes.Stopped)
        {
            await bus.Publish(stopped).ConfigureAwait(false);
        }
    }
}
