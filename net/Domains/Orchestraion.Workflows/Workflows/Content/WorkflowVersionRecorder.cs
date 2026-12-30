using Orchestraion.Workflows.Aggregate;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Events;
using Orchestraion.Workflows.Git;

namespace Orchestraion.Workflows.Content;

public static class WorkflowVersionRecorder
{
    public static WorkflowVersionRecorded Record(
        Guid workflowId,
        WorkflowSourceRef source,
        long sequence,
        GitCommitInfo commit,
        string name
    ) =>
        new()
        {
            WorkflowId = workflowId,
            VersionId = Guid.NewGuid(),
            Sequence = sequence,
            Source = source,
            CommitSha = commit.Sha,
            Name = name,
            Message = commit.Message,
            Author = commit.Author,
            CommittedAt = commit.Timestamp,
        };

    /// <summary>
    /// Builds version events for commits added to the workflow's ref since the last recorded version.
    /// </summary>
    public static async Task<IReadOnlyList<WorkflowVersionRecorded>> Sync(
        WorkflowContentStore store,
        Workflow workflow,
        CancellationToken cancellationToken
    )
    {
        var source = workflow.Source;

        var commits = await store.CommitsSince(source, workflow.Head?.CommitSha, cancellationToken);
        var events = new List<WorkflowVersionRecorded>();
        var known = workflow.Versions.Select(v => v.CommitSha).ToHashSet(StringComparer.Ordinal);
        var name = workflow.Name;
        var sequence = workflow.HeadSequence;

        foreach (var commit in commits)
        {
            if (!known.Add(commit.Sha))
            {
                continue;
            }

            try
            {
                name = (await store.Read(source, commit.Sha, cancellationToken)).Name;
            }
            catch (CommandValidationException)
            {
                // Record the commit anyway so it shows in history; it cannot be published until fixed.
            }

            events.Add(Record(workflow.Id, source, ++sequence, commit, name));
        }

        return events;
    }
}
