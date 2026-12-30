using Orchestraion.GitHub.Documents;
using Orchestraion.Orchestrator.Contracts;
using Marten;

namespace Orchestraion.GitHub.Handlers;

public static class TrackedWorkItemTerminalHandler
{
    public static async Task Handle(TrackedWorkItemTerminal message, IDocumentSession session)
    {
        var arms = await session
            .Query<ArmedNodeWake>()
            .Where(arm => arm.WorkItemId == message.WorkItemId)
            .ToListAsync();
        foreach (var arm in arms)
        {
            session.Delete(arm);
        }

        if (arms.Count > 0)
        {
            await session.SaveChangesAsync();
        }
    }
}
