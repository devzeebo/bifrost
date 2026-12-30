using Orchestraion.MessageBus;
using Orchestraion.Workflows.Aggregate;
using Orchestraion.Workflows.Content;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Events;
using Orchestraion.Workflows.Projections;
using Orchestraion.Workflows.ValueObjects;
using Marten;

namespace Orchestraion.Workflows.Commands;

public static class CreateWorkflowHandler
{
    [WolverinePost("/create-workflow"), EmptyResponse]
    public static async Task Handle(
        CreateWorkflowApi.Command command,
        IDocumentSession session,
        WorkflowContentStore store,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        command = command with
        {
            Source = await RepositoryReferenceResolver.Resolve(
                command.Source,
                bus,
                cancellationToken
            ),
        };

        if (await session.LoadAsync<WorkflowView.Model>(command.Id, cancellationToken) is not null)
        {
            throw new CommandValidationException($"Workflow {command.Id} already exists.");
        }

        var (source, content, commit) = command.Nodes is null
            ? await Register(command, store, cancellationToken)
            : await WriteInitial(command, store, cancellationToken);

        session.Events.StartStream<Workflow>(
            command.Id,
            new WorkflowRegistered
            {
                Id = command.Id,
                Name = content.Name,
                Source = source,
            },
            WorkflowVersionRecorder.Record(command.Id, source, 1, commit, content.Name)
        );
    }

    static async Task<(
        WorkflowSourceRef Source,
        WorkflowDirectoryCodec.Content Content,
        Git.GitCommitInfo Commit
    )> Register(
        CreateWorkflowApi.Command command,
        WorkflowContentStore store,
        CancellationToken cancellationToken
    )
    {
        var source = WorkflowContentStore.Normalize(command.Source);
        var commits = await store.CommitsSince(source, null, cancellationToken);
        if (commits.Count == 0)
        {
            throw new CommandValidationException(
                $"No workflow found at '{source.Subpath}' on '{source.Ref}' in {source.Repository}."
            );
        }

        var commit = commits[^1];
        var content = await store.Read(source, commit.Sha, cancellationToken);
        return (source, content, commit);
    }

    static async Task<(
        WorkflowSourceRef Source,
        WorkflowDirectoryCodec.Content Content,
        Git.GitCommitInfo Commit
    )> WriteInitial(
        CreateWorkflowApi.Command command,
        WorkflowContentStore store,
        CancellationToken cancellationToken
    )
    {
        var graph = WorkflowGraphValidation.Validate(
            command.Name,
            command.Nodes,
            command.Connections
        );
        var source = WorkflowContentStore.Normalize(command.Source);
        var content = new WorkflowDirectoryCodec.Content(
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
                $"Create workflow {content.Name}",
                cancellationToken
            );
            return (source, content, commit);
        }
        catch (ConcurrencyConflictException)
        {
            throw new CommandValidationException(
                $"A workflow already exists at '{source.Subpath}' on '{source.Ref}' in {source.Repository}."
            );
        }
    }
}
