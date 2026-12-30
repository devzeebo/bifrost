using Orchestraion.Workflows.Aggregate;
using Orchestraion.Workflows.Content;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Events;
using Orchestraion.Workflows.ValueObjects;
using Marten;

namespace Orchestraion.Workflows.Commands;

public static class SaveWorkflowHandler
{
    [WolverinePost("/save-workflow"), EmptyResponse]
    public static async Task Handle(
        SaveWorkflowApi.Command command,
        IDocumentSession session,
        WorkflowContentStore store,
        CancellationToken cancellationToken
    )
    {
        var graph = WorkflowGraphValidation.Validate(
            command.Name,
            command.Nodes,
            command.Connections
        );

        var stream = await session.Events.FetchForWriting<Workflow>(command.Id, cancellationToken);
        var workflow = stream.Aggregate;
        if (workflow is null || workflow.IsDeleted)
        {
            throw new NotFoundException($"Workflow {command.Id} not found.");
        }

        var source = workflow.Source;

        // Pick up commits made outside OrchestrAIon first so they count as changes since the editor opened.
        var synced = await WorkflowVersionRecorder.Sync(store, workflow, cancellationToken);
        var headSequence = synced.Count > 0 ? synced[^1].Sequence : workflow.HeadSequence;
        var headCommit = synced.Count > 0 ? synced[^1].CommitSha : workflow.Head?.CommitSha;

        if (!command.Overwrite && headSequence != command.ExpectedVersion)
        {
            throw new ConcurrencyConflictException("Workflow changed since it was opened.");
        }

        var content = new WorkflowDirectoryCodec.Content(
            command.Name.Trim(),
            graph.Nodes,
            graph.Connections
        );
        var commit = await store.Write(
            source,
            content,
            headCommit,
            string.IsNullOrWhiteSpace(command.Message)
                ? $"Update workflow {content.Name}"
                : command.Message.Trim(),
            cancellationToken
        );

        var events = new List<object>(synced);
        var known = workflow.Versions.Select(v => v.CommitSha).Concat(synced.Select(v => v.CommitSha));
        if (!known.Contains(commit.Sha, StringComparer.Ordinal))
        {
            events.Add(
                WorkflowVersionRecorder.Record(
                    workflow.Id,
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
