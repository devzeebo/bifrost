namespace Orchestraion.Workflows.Git;

/// <summary>
/// Replaces the contents of <see cref="WorkflowSource.Subpath"/> on a branch with <see cref="Files"/>
/// and publishes the resulting commit.
/// </summary>
public sealed record GitCommitRequest
{
    public required WorkflowSource Source { get; init; }

    /// <summary>Complete file set for the subpath. Files absent from this list are removed.</summary>
    public required IReadOnlyList<GitFile> Files { get; init; }

    public required string Message { get; init; }
    public required GitIdentity Author { get; init; }

    /// <summary>
    /// Commit the caller based its edit on. The commit is rejected with <see cref="GitConflictException"/>
    /// when the subpath changed between this commit and the current head of the branch.
    /// <c>null</c> means the caller expects the branch (or subpath) not to exist yet.
    /// </summary>
    public string? ExpectedBaseCommit { get; init; }
}
