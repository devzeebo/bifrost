using Orchestraion.DelegateWorkflow.Aggregate;
using Orchestraion.DelegateWorkflow.Content;
using Marten;

namespace Orchestraion.DelegateWorkflow.Commands;

public static class SyncDelegateWorkflowHandler
{
    [WolverinePost("/sync-delegate-workflow"), EmptyResponse]
    public static async Task Handle(
        SyncDelegateWorkflowApi.Command command,
        IDocumentSession session,
        DelegateWorkflowContentStore store,
        CancellationToken cancellationToken
    )
    {
        var stream = await session.Events.FetchForWriting<DelegateWorkflowDefinition>(
            command.Id,
            cancellationToken
        );
        if (stream.Aggregate is not { IsDeleted: false } definition)
        {
            throw new NotFoundException($"Delegate workflow {command.Id} not found.");
        }

        var events = await DelegateWorkflowVersionRecorder.Sync(store, definition, cancellationToken);
        if (events.Count > 0)
        {
            stream.AppendMany(events.ToArray<object>());
        }
    }
}
