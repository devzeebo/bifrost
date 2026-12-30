using Orchestraion.Workflows.Aggregate;
using Orchestraion.Workflows.Content;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Events;
using Orchestraion.Workflows.Projections;
using Marten;

namespace Orchestraion.Workflows.Commands;

public static class PublishWorkflowVersionHandler
{
    [WolverinePost("/publish-workflow-version"), EmptyResponse]
    public static async Task Handle(
        PublishWorkflowVersionApi.Command command,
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

        var version =
            workflow.Versions.FirstOrDefault(v => v.VersionId == command.VersionId)
            ?? throw new NotFoundException(
                $"Workflow {command.Id} has no version {command.VersionId}."
            );

        if (workflow.PublishedVersionId == version.VersionId)
        {
            return;
        }

        // Only a version that parses and validates can become the version that runs.
        var recorded =
            await session.LoadAsync<WorkflowVersionView.Model>(version.VersionId, cancellationToken)
            ?? throw new NotFoundException(
                $"Workflow {command.Id} version {command.VersionId} not found."
            );
        await store.Read(recorded.Source, recorded.CommitSha, cancellationToken);

        stream.AppendOne(
            new WorkflowPublished
            {
                VersionId = version.VersionId,
                Sequence = version.Sequence,
                PreviousVersionId = workflow.PublishedVersionId,
            }
        );
    }
}
