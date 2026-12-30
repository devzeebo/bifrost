using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Git;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Orchestraion.Workflows.Content;

/// <summary>
/// Reads and writes workflow content through the configured <see cref="IWorkflowGitProvider"/>.
/// Content addressed by commit SHA is immutable, so parsed content is cached.
/// </summary>
public sealed class WorkflowContentStore(
    IWorkflowGitProvider git,
    IOptions<WorkflowRepositoryOptions> options
)
{
    public WorkflowRepositoryOptions Options => options.Value;

    public static WorkflowSource ToSource(WorkflowSourceRef source) =>
        new WorkflowSource(source.Repository, source.Subpath, source.Ref).Normalize();

    public static WorkflowSourceRef Normalize(WorkflowSourceRef source)
    {
        if (string.IsNullOrWhiteSpace(source.Repository))
        {
            throw new CommandValidationException("Workflow source repository is required.");
        }

        if (string.IsNullOrWhiteSpace(source.Ref))
        {
            throw new CommandValidationException("Workflow source ref is required.");
        }

        var normalized = ToSource(source);
        return new WorkflowSourceRef
        {
            Repository = normalized.Repository,
            RepositoryId = source.RepositoryId,
            Subpath = normalized.Subpath,
            Ref = normalized.Ref,
        };
    }

    public async Task<WorkflowDirectoryCodec.Content> Read(
        WorkflowSourceRef source,
        string commitSha,
        CancellationToken cancellationToken = default
    )
    {
        var key = (source.Repository, WorkflowSource.NormalizeSubpath(source.Subpath), commitSha);
        if (_cache.TryGetValue(key, out WorkflowDirectoryCodec.Content? cached) && cached is not null)
        {
            return cached;
        }

        var files = await Map(
            () => git.ReadTree(ToSource(source), commitSha, cancellationToken)
        );
        var content = WorkflowDirectoryCodec.Read(files);
        _cache.Set(key, content, new MemoryCacheEntryOptions { Size = 1 });
        return content;
    }

    /// <summary>Commits touching the workflow directory after <paramref name="sinceCommit"/>, oldest first.</summary>
    public Task<IReadOnlyList<GitCommitInfo>> CommitsSince(
        WorkflowSourceRef source,
        string? sinceCommit,
        CancellationToken cancellationToken = default
    ) => Map(() => git.ListCommits(ToSource(source), sinceCommit, cancellationToken));

    public Task<GitCommitInfo> Write(
        WorkflowSourceRef source,
        WorkflowDirectoryCodec.Content content,
        string? baseCommit,
        string message,
        CancellationToken cancellationToken = default
    ) =>
        Map(() =>
            git.Commit(
                new GitCommitRequest
                {
                    Source = ToSource(source),
                    Files = WorkflowDirectoryCodec.Write(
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
