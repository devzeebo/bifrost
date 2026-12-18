using Bifrost.DelegateWorkflow.Aggregate;
using Bifrost.DelegateWorkflow.Content;
using Marten;

namespace Bifrost.DelegateWorkflow.Commands;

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
