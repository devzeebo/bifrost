using Orchestraion.TrackedWorkItems.Dispatch;
using Orchestraion.WorkerNodes.Aggregate;
using Orchestraion.WorkerNodes.Events;
using Marten;
using Contract = Orchestraion.Orchestrator.Contracts.WorkerNodeRegistered;

namespace Orchestraion.WorkerNodes.Commands;

public static class RegisterWorkerNodeHandler
{
    public static async Task<ProcessWorkItemDispatch?> Handle(
        Contract.Command message,
        IDocumentSession session
    )
    {
        if (await session.Events.FetchStreamStateAsync(message.Id) is not null)
        {
            return null;
        }

        session.Events.StartStream<WorkerNode>(
            message.Id,
            new WorkerNodeRegistered(message.Id, DateTimeOffset.UtcNow)
        );
        // Registration proves reachability; the worker starts online and eligible for dispatch.
        return new ProcessWorkItemDispatch();
    }
}
