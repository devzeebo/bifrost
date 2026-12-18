using Bifrost.DelegateWorkflow.Aggregate;
using Bifrost.DelegateWorkflow.Content;
using Bifrost.DelegateWorkflow.Events;
using Bifrost.MessageBus;
using Marten;

namespace Bifrost.DelegateWorkflow.Commands;

public static class SetDelegateWorkflowSourceHandler
{
    [WolverinePost("/set-delegate-workflow-source"), EmptyResponse]
    public static async Task Handle(
        SetDelegateWorkflowSourceApi.Command command,
        IDocumentSession session,
        DelegateWorkflowContentStore store,
        IBifrostBus bus,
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

        var source = DelegateWorkflowContentStore.Normalize(
            await RepositoryReferenceResolver.Resolve(command.Source, bus, cancellationToken)
        );
        var commits = await store.CommitsSince(source, null, cancellationToken);
        if (commits.Count == 0)
        {
            throw new CommandValidationException(
                $"No delegate workflow found at '{source.Subpath}' on '{source.Ref}' in {source.Repository}."
            );
        }

        var commit = commits[^1];
        var content = await store.Read(source, commit.Sha, cancellationToken);
        stream.AppendMany(
            new DelegateWorkflowSourceChanged { Source = source },
            DelegateWorkflowVersionRecorder.Record(
                definition.Id,
                source,
                definition.HeadSequence + 1,
                commit,
                content.Name
            )
        );
    }
}
