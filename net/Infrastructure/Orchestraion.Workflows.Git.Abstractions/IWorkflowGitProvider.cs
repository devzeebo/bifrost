namespace Orchestraion.Workflows.Git;

/// <summary>
/// Strategy for reading and writing workflow definitions in a git repository.
/// Commits are immutable, so anything read by commit SHA may be cached by callers.
/// </summary>
public interface IWorkflowGitProvider
{
    /// <summary>Resolves a branch or tag to the commit it currently points at.</summary>
    /// <exception cref="GitNotFoundException">The repository or ref does not exist.</exception>
    Task<string> ResolveRef(WorkflowSource source, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists, oldest first, the commits on the source ref that changed the source subpath.
    /// When <paramref name="sinceCommit"/> is <c>null</c> only the newest such commit is returned;
    /// otherwise every matching commit after <paramref name="sinceCommit"/> is returned.
    /// </summary>
    /// <exception cref="GitNotFoundException">The repository or ref does not exist.</exception>
    Task<IReadOnlyList<GitCommitInfo>> ListCommits(
        WorkflowSource source,
        string? sinceCommit,
        CancellationToken cancellationToken = default
    );

    /// <summary>Reads every file under the source subpath at <paramref name="commit"/>.</summary>
    /// <exception cref="GitNotFoundException">The commit or subpath does not exist.</exception>
    Task<IReadOnlyList<GitFile>> ReadTree(
        WorkflowSource source,
        string commit,
        CancellationToken cancellationToken = default
    );

    /// <summary>Writes a commit to the source branch and publishes it to the remote.</summary>
    /// <exception cref="GitConflictException">The subpath changed since the expected base commit.</exception>
    Task<GitCommitInfo> Commit(
        GitCommitRequest request,
        CancellationToken cancellationToken = default
    );
}
