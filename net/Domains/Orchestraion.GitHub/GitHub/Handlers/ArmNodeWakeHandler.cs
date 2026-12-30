using Orchestraion.GitHub.Documents;
using Orchestraion.Wake.Contracts;
using Marten;

namespace Orchestraion.GitHub.Handlers;

public static class ArmNodeWakeHandler
{
    public static async Task Handle(ArmNodeWake message, IDocumentSession session)
    {
        if (!string.Equals(message.Source, GitHubMatch.Source, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!GitHubMatch.TryRead(message.Match, out var owner, out var repo, out var pullNumber))
        {
            return;
        }

        session.Store(
            new ArmedNodeWake
            {
                Id = ArmedNodeWake.Identity(message.WorkItemId, message.NodeId),
                WorkItemId = message.WorkItemId,
                NodeId = message.NodeId,
                Owner = owner,
                Repo = repo,
                PullNumber = pullNumber,
            }
        );
        await session.SaveChangesAsync();
    }
}
