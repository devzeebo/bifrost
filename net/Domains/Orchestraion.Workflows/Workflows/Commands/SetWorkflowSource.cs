using Orchestraion.MessageBus;
using Orchestraion.Workflows.Aggregate;
using Orchestraion.Workflows.Content;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Events;
using Marten;

namespace Orchestraion.Workflows.Commands;

public static class SetWorkflowSourceHandler
{
    [WolverinePost("/set-workflow-source"), EmptyResponse]
    public static async Task Handle(
        SetWorkflowSourceApi.Command command,
        IDocumentSession session,
        WorkflowContentStore store,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        var stream = await session.Events.FetchForWriting<Workflow>(command.Id, cancellationToken);
        if (stream.Aggregate is not { IsDeleted: false } workflow)
        {
            throw new NotFoundException($"Workflow {command.Id} not found.");
        }

        var source = WorkflowContentStore.Normalize(
            await RepositoryReferenceResolver.Resolve(command.Source, bus, cancellationToken)
        );
        var commits = await store.CommitsSince(source, null, cancellationToken);
        if (commits.Count == 0)
        {
            throw new CommandValidationException(
                $"No workflow found at '{source.Subpath}' on '{source.Ref}' in {source.Repository}."
            );
        }

        var commit = commits[^1];
        var content = await store.Read(source, commit.Sha, cancellationToken);
        stream.AppendMany(
            new WorkflowSourceChanged { Source = source },
            WorkflowVersionRecorder.Record(
                workflow.Id,
                source,
                workflow.HeadSequence + 1,
                commit,
                content.Name
            )
        );
    }
}
