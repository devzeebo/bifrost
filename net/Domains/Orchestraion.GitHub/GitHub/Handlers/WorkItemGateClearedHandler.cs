using Orchestraion.GitHub.Documents;
using Orchestraion.Orchestrator.Contracts;
using Marten;

namespace Orchestraion.GitHub.Handlers;

public static class WorkItemGateClearedHandler
{
    public static async Task Handle(WorkItemGateCleared message, IDocumentSession session)
    {
        session.Delete<ArmedNodeWake>(ArmedNodeWake.Identity(message.WorkItemId, message.GateNodeId));
        await session.SaveChangesAsync();
    }
}
