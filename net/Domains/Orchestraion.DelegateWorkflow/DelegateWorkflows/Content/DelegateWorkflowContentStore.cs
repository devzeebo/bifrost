using Orchestraion.Workflows.Git;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Orchestraion.DelegateWorkflow.Content;

/// <summary>
/// Reads and writes delegate workflow content through the configured <see cref="IWorkflowGitProvider"/>.
/// Content addressed by commit SHA is immutable, so parsed content is cached.
/// </summary>
public sealed class DelegateWorkflowContentStore(
    IWorkflowGitProvider git,
    IOptions<DelegateWorkflowRepositoryOptions> options
)
{
    public static WorkflowSource ToSource(DelegateWorkflowSourceRef source) =>
        new WorkflowSource(source.Repository, source.Subpath, source.Ref).Normalize();

    public static DelegateWorkflowSourceRef Normalize(DelegateWorkflowSourceRef source)
    {
        if (string.IsNullOrWhiteSpace(source.Repository))
        {
            throw new CommandValidationException("Delegate workflow source repository is required.");
        }

        if (string.IsNullOrWhiteSpace(source.Ref))
        {
            throw new CommandValidationException("Delegate workflow source ref is required.");
        }

        var normalized = ToSource(source);
        return new DelegateWorkflowSourceRef
        {
            Repository = normalized.Repository,
            RepositoryId = source.RepositoryId,
            Subpath = normalized.Subpath,
            Ref = normalized.Ref,
        };
    }

    public async Task<DelegateWorkflowDirectoryCodec.Content> Read(
        DelegateWorkflowSourceRef source,
        string commitSha,
        CancellationToken cancellationToken = default
    )
    {
        var key = (source.Repository, WorkflowSource.NormalizeSubpath(source.Subpath), commitSha);
        if (
            _cache.TryGetValue(key, out DelegateWorkflowDirectoryCodec.Content? cached)
            && cached is not null
        )
        {
            return cached;
        }

        var files = await Map(() => git.ReadTree(ToSource(source), commitSha, cancellationToken));
        var content = DelegateWorkflowDirectoryCodec.Read(files);
        _cache.Set(key, content, new MemoryCacheEntryOptions { Size = 1 });
        return content;
    }

    /// <summary>Commits touching the directory after <paramref name="sinceCommit"/>, oldest first.</summary>
    public Task<IReadOnlyList<GitCommitInfo>> CommitsSince(
        DelegateWorkflowSourceRef source,
        string? sinceCommit,
        CancellationToken cancellationToken = default
    ) => Map(() => git.ListCommits(ToSource(source), sinceCommit, cancellationToken));

    public Task<GitCommitInfo> Write(
        DelegateWorkflowSourceRef source,
        DelegateWorkflowDirectoryCodec.Content content,
        string? baseCommit,
        string message,
        CancellationToken cancellationToken = default
    ) =>
        Map(() =>
            git.Commit(
                new GitCommitRequest
                {
                    Source = ToSource(source),
                    Files = DelegateWorkflowDirectoryCodec.Write(
                        content.Name,
                        content.Nodes,
                        content.Connections
                    ),
                    Message = message,
                    Author = new GitIdentity(options.Value.AuthorName, options.Value.AuthorEmail),
                    ExpectedBaseCommit = baseCommit,
                },
                cancellationToken
            )
        );

    static async Task<T> Map<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (GitNotFoundException ex)
        {
            throw new NotFoundException(ex.Message);
        }
        catch (GitConflictException ex)
        {
            throw new ConcurrencyConflictException(ex.Message);
        }
    }

    readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 512 });
}
