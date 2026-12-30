using Orchestraion.DelegateWorkflow.Aggregate;
using Orchestraion.DelegateWorkflow.Content;
using Orchestraion.DelegateWorkflow.Events;
using Orchestraion.DelegateWorkflow.Projections;
using Orchestraion.DelegateWorkflow.ValueObjects;
using Orchestraion.MessageBus;
using Orchestraion.Workflows.Git;
using Marten;

namespace Orchestraion.DelegateWorkflow.Commands;

public static class CreateDelegateWorkflowHandler
{
    [WolverinePost("/create-delegate-workflow"), EmptyResponse]
    public static async Task Handle(
        CreateDelegateWorkflowApi.Command command,
        IDocumentSession session,
        DelegateWorkflowContentStore store,
        ISubWorkflowCatalog catalog,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        command = command with
        {
            Source = await RepositoryReferenceResolver.Resolve(command.Source, bus, cancellationToken),
        };

        if (await session.LoadAsync<DelegateWorkflowView.Model>(command.Id, cancellationToken) is not null)
        {
            throw new CommandValidationException($"Delegate workflow {command.Id} already exists.");
        }

        var (source, content, commit) = command.Nodes is null
            ? await Register(command, store, cancellationToken)
            : await WriteInitial(command, store, catalog, cancellationToken);

        session.Events.StartStream<DelegateWorkflowDefinition>(
            command.Id,
            new DelegateWorkflowRegistered
            {
                Id = command.Id,
                Name = content.Name,
                Source = source,
            },
            DelegateWorkflowVersionRecorder.Record(command.Id, source, 1, commit, content.Name)
        );
    }

    static async Task<(
        DelegateWorkflowSourceRef Source,
        DelegateWorkflowDirectoryCodec.Content Content,
        GitCommitInfo Commit
    )> Register(
        CreateDelegateWorkflowApi.Command command,
        DelegateWorkflowContentStore store,
        CancellationToken cancellationToken
    )
    {
        var source = DelegateWorkflowContentStore.Normalize(command.Source);
        var commits = await store.CommitsSince(source, null, cancellationToken);
        if (commits.Count == 0)
        {
            throw new CommandValidationException(
                $"No delegate workflow found at '{source.Subpath}' on '{source.Ref}' in {source.Repository}."
            );
        }

        var commit = commits[^1];
        var content = await store.Read(source, commit.Sha, cancellationToken);
        return (source, content, commit);
    }

    static async Task<(
        DelegateWorkflowSourceRef Source,
        DelegateWorkflowDirectoryCodec.Content Content,
        GitCommitInfo Commit
    )> WriteInitial(
        CreateDelegateWorkflowApi.Command command,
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
        var source = DelegateWorkflowContentStore.Normalize(command.Source);
        var content = new DelegateWorkflowDirectoryCodec.Content(
            command.Name.Trim(),
            graph.Nodes,
            graph.Connections
        );

        try
        {
            var commit = await store.Write(
                source,
                content,
                baseCommit: null,
                $"Create delegate workflow {content.Name}",
                cancellationToken
            );
            return (source, content, commit);
        }
        catch (ConcurrencyConflictException)
        {
            throw new CommandValidationException(
                $"A delegate workflow already exists at '{source.Subpath}' on '{source.Ref}' in {source.Repository}."
            );
        }
    }
}
