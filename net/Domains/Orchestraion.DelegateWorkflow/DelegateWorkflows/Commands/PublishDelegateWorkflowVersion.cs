using Orchestraion.DelegateWorkflow.Aggregate;
using Orchestraion.DelegateWorkflow.Content;
using Orchestraion.DelegateWorkflow.Events;
using Orchestraion.DelegateWorkflow.Projections;
using Orchestraion.DelegateWorkflow.ValueObjects;
using Marten;

namespace Orchestraion.DelegateWorkflow.Commands;

public static class PublishDelegateWorkflowVersionHandler
{
    [WolverinePost("/publish-delegate-workflow-version"), EmptyResponse]
    public static async Task Handle(
        PublishDelegateWorkflowVersionApi.Command command,
        IDocumentSession session,
        DelegateWorkflowContentStore store,
        ISubWorkflowCatalog catalog,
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

        var version =
            definition.Versions.FirstOrDefault(v => v.VersionId == command.VersionId)
            ?? throw new NotFoundException(
                $"Delegate workflow {command.Id} has no version {command.VersionId}."
            );

        if (definition.PublishedVersionId == version.VersionId)
        {
            return;
        }

        // Only a version that parses and validates against its sub-workflows can become the version that runs.
        var recorded =
            await session.LoadAsync<DelegateWorkflowVersionView.Model>(
                version.VersionId,
                cancellationToken
            )
            ?? throw new NotFoundException(
                $"Delegate workflow {command.Id} version {command.VersionId} not found."
            );
        var content = await store.Read(recorded.Source, recorded.CommitSha, cancellationToken);
        await catalog.Validate(content.Name, content.Nodes, content.Connections, cancellationToken);

        stream.AppendOne(
            new DelegateWorkflowPublished
            {
                VersionId = version.VersionId,
                Sequence = version.Sequence,
                PreviousVersionId = definition.PublishedVersionId,
            }
        );
    }
}
