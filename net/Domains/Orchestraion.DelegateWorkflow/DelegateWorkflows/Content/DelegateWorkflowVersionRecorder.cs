using Orchestraion.DelegateWorkflow.Aggregate;
using Orchestraion.DelegateWorkflow.Events;
using Orchestraion.Workflows.Git;

namespace Orchestraion.DelegateWorkflow.Content;

public static class DelegateWorkflowVersionRecorder
{
    public static DelegateWorkflowVersionRecorded Record(
        Guid delegateWorkflowId,
        DelegateWorkflowSourceRef source,
        long sequence,
        GitCommitInfo commit,
        string name
    ) =>
        new()
        {
            DelegateWorkflowId = delegateWorkflowId,
            VersionId = Guid.NewGuid(),
            Sequence = sequence,
            Source = source,
            CommitSha = commit.Sha,
            Name = name,
            Message = commit.Message,
            Author = commit.Author,
            CommittedAt = commit.Timestamp,
        };

    /// <summary>Builds version events for commits added to the ref since the last recorded version.</summary>
    public static async Task<IReadOnlyList<DelegateWorkflowVersionRecorded>> Sync(
        DelegateWorkflowContentStore store,
        DelegateWorkflowDefinition definition,
        CancellationToken cancellationToken
    )
    {
        var source = definition.Source;
        var commits = await store.CommitsSince(source, definition.Head?.CommitSha, cancellationToken);
        var events = new List<DelegateWorkflowVersionRecorded>();
        var known = definition.Versions.Select(v => v.CommitSha).ToHashSet(StringComparer.Ordinal);
        var name = definition.Name;
        var sequence = definition.HeadSequence;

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

            events.Add(Record(definition.Id, source, ++sequence, commit, name));
        }

        return events;
    }
}
