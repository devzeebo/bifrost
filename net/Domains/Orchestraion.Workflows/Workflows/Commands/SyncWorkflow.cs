using Orchestraion.Workflows.Aggregate;
using Orchestraion.Workflows.Content;
using Orchestraion.Workflows.Contracts;
using Marten;

namespace Orchestraion.Workflows.Commands;

public static class SyncWorkflowHandler
{
    [WolverinePost("/sync-workflow"), EmptyResponse]
    public static async Task Handle(
        SyncWorkflowApi.Command command,
        IDocumentSession session,
        WorkflowContentStore store,
        CancellationToken cancellationToken
    )
    {
        var stream = await session.Events.FetchForWriting<Workflow>(command.Id, cancellationToken);
        if (stream.Aggregate is not { IsDeleted: false } workflow)
        {
            throw new NotFoundException($"Workflow {command.Id} not found.");
        }

        var events = await WorkflowVersionRecorder.Sync(store, workflow, cancellationToken);
        if (events.Count > 0)
        {
            stream.AppendMany(events.ToArray<object>());
        }
    }
}
