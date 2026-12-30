using Orchestraion.DelegateWorkflow.Aggregate;
using Orchestraion.DelegateWorkflow.Content;
using Orchestraion.DelegateWorkflow.ValueObjects;
using Marten;

namespace Orchestraion.DelegateWorkflow.Commands;

public static class SaveDelegateWorkflowHandler
{
    [WolverinePost("/save-delegate-workflow"), EmptyResponse]
    public static async Task Handle(
        SaveDelegateWorkflowApi.Command command,
        IDocumentSession session,
        DelegateWorkflowContentStore store,
        ISubWorkflowCatalog catalog,
        CancellationToken cancellationToken
    )
    {
        var graph = await catalog.Validate(
            command.Name,
            command.Nodes,
            command.Connections,
            cancellationToken
        );

        var stream = await session.Events.FetchForWriting<DelegateWorkflowDefinition>(
            command.Id,
            cancellationToken
        );
        if (stream.Aggregate is not { IsDeleted: false } definition)
        {
            throw new NotFoundException($"Delegate workflow {command.Id} not found.");
        }

        var source = definition.Source;
        var synced = await DelegateWorkflowVersionRecorder.Sync(store, definition, cancellationToken);
        var headSequence = synced.Count > 0 ? synced[^1].Sequence : definition.HeadSequence;
        var headCommit = synced.Count > 0 ? synced[^1].CommitSha : definition.Head?.CommitSha;

        if (!command.Overwrite && headSequence != command.ExpectedVersion)
        {
            throw new ConcurrencyConflictException("Delegate workflow changed since it was opened.");
        }

        var content = new DelegateWorkflowDirectoryCodec.Content(
            command.Name.Trim(),
            graph.Nodes,
            graph.Connections
        );
        var commit = await store.Write(
            source,
            content,
            headCommit,
            string.IsNullOrWhiteSpace(command.Message)
                ? $"Update delegate workflow {content.Name}"
                : command.Message.Trim(),
            cancellationToken
        );

        var events = new List<object>(synced);
        var known = definition
            .Versions.Select(v => v.CommitSha)
            .Concat(synced.Select(v => v.CommitSha));
        if (!known.Contains(commit.Sha, StringComparer.Ordinal))
        {
            events.Add(
                DelegateWorkflowVersionRecorder.Record(
                    definition.Id,
                    source,
                    headSequence + 1,
                    commit,
                    content.Name
                )
            );
        }

        if (events.Count > 0)
        {
            stream.AppendMany(events.ToArray());
        }
    }
}
