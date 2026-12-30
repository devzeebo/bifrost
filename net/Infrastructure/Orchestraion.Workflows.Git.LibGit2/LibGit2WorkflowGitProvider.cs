using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using LibGit2Sharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Orchestraion.Workflows.Git.LibGit2;

/// <summary>
/// <see cref="IWorkflowGitProvider"/> backed by LibGit2Sharp. Remote repositories get a bare clone in a
/// local cache directory that is fetched before reads and writes. Local working repositories (a path
/// containing a <c>.git</c> directory, as under <c>.workflows/&lt;slug&gt;/</c>) are used directly as the
/// local cache: no fetch, and the commit is pushed only when an <c>origin</c> remote is configured to track.
/// </summary>
public sealed class LibGit2WorkflowGitProvider : IWorkflowGitProvider
{
    const string Remote = "origin";

    static readonly string[] FetchRefSpecs =
    [
        "+refs/heads/*:refs/heads/*",
        "+refs/tags/*:refs/tags/*",
    ];

    public Task<string> ResolveRef(
        WorkflowSource source,
        CancellationToken cancellationToken = default
    ) =>
        Run(
            source.Repository,
            repo =>
            {
                Sync(repo, source.Repository);
                return RequireCommit(repo, source.Ref).Sha;
            }
        );

    public Task<IReadOnlyList<GitCommitInfo>> ListCommits(
        WorkflowSource source,
        string? sinceCommit,
        CancellationToken cancellationToken = default
    ) =>
        Run<IReadOnlyList<GitCommitInfo>>(
            source.Repository,
            repo =>
            {
                Sync(repo, source.Repository);
                var head = RequireCommit(repo, source.Ref);
                var subpath = WorkflowSource.NormalizeSubpath(source.Subpath);

                var filter = new CommitFilter
                {
                    IncludeReachableFrom = head,
                    SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Time,
                };
                if (sinceCommit is not null && repo.Lookup<Commit>(sinceCommit) is { } since)
                {
                    filter.ExcludeReachableFrom = since;
                }

                var matches = new List<GitCommitInfo>();
                foreach (var commit in repo.Commits.QueryBy(filter))
                {
                    if (!ChangedSubpath(commit, subpath))
                    {
                        continue;
                    }

                    matches.Add(ToInfo(commit));
                    if (sinceCommit is null)
                    {
                        break;
                    }
                }

                matches.Reverse();
                return matches;
            }
        );

    public Task<IReadOnlyList<GitFile>> ReadTree(
        WorkflowSource source,
        string commit,
        CancellationToken cancellationToken = default
    ) =>
        Run<IReadOnlyList<GitFile>>(
            source.Repository,
            repo =>
            {
                var found = repo.Lookup<Commit>(commit);
                if (found is null)
                {
                    // The cache may predate the commit; fetch once and retry.
                    Sync(repo, source.Repository);
                    found = repo.Lookup<Commit>(commit);
                }

                if (found is null)
                {
                    throw new GitNotFoundException(
                        $"Commit {commit} was not found in {source.Repository}."
                    );
                }

                var subpath = WorkflowSource.NormalizeSubpath(source.Subpath);
                Tree tree;
                if (subpath.Length == 0)
                {
                    tree = found.Tree;
                }
                else
                {
                    tree =
                        found[subpath]?.Target as Tree
                        ?? throw new GitNotFoundException(
                            $"Path '{subpath}' was not found at commit {commit}."
                        );
                }

                var files = new List<GitFile>();
                Collect(tree, string.Empty, files);
                return files;
            }
        );

    public Task<GitCommitInfo> Commit(
        GitCommitRequest request,
        CancellationToken cancellationToken = default
    ) =>
        Run(
            request.Source.Repository,
            repo =>
            {
                var source = request.Source.Normalize();
                Sync(repo, source.Repository);

                var branchRef = $"refs/heads/{source.Ref}";
                var head = repo.Refs[branchRef]?.ResolveToDirectReference()?.Target as Commit;
                EnsureBaseUnchanged(repo, head, request.ExpectedBaseCommit, source.Subpath);

                var definition = head is null ? new TreeDefinition() : TreeDefinition.From(head);
                if (source.Subpath.Length > 0)
                {
                    definition.Remove(source.Subpath);
                }
                else
                {
                    definition = new TreeDefinition();
                }

                foreach (var file in request.Files)
                {
                    var path = WorkflowSource.NormalizeSubpath(file.Path);
                    var target = source.Subpath.Length == 0 ? path : $"{source.Subpath}/{path}";
                    using var stream = new MemoryStream(file.Content);
                    var blob = repo.ObjectDatabase.CreateBlob(stream);
                    definition.Add(target, blob, Mode.NonExecutableFile);
                }

                var tree = repo.ObjectDatabase.CreateTree(definition);
                if (head is not null && head.Tree.Sha == tree.Sha)
                {
                    // Nothing changed; report the newest commit that last touched the subpath.
                    var latest = repo.Commits.QueryBy(
                        new CommitFilter
                        {
                            IncludeReachableFrom = head,
                            SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Time,
                        }
                    ).FirstOrDefault(c => ChangedSubpath(c, source.Subpath));
                    return ToInfo(latest ?? head);
                }

                var signature = new Signature(
                    request.Author.Name,
                    request.Author.Email,
                    DateTimeOffset.UtcNow
                );
                var parents = head is null ? [] : new[] { head };
                var created = repo.ObjectDatabase.CreateCommit(
                    signature,
                    signature,
                    request.Message,
                    tree,
                    parents,
                    prettifyMessage: false
                );

                if (HasRemote(repo))
                {
                    Push(repo, source.Repository, created.Sha, source.Ref);
                }

                repo.Refs.Add(branchRef, created.Id, allowOverwrite: true);

                var branch = repo.Branches[source.Ref];
                if (!repo.Info.IsBare && branch is not null)
                {
                    Commands.Checkout(
                        repo,
                        branch,
                        new CheckoutOptions { CheckoutModifiers = CheckoutModifiers.Force }
                    );
                }

                return ToInfo(created);
            }
        );

    static void EnsureBaseUnchanged(
        Repository repo,
        Commit? head,
        string? expectedBaseCommit,
        string subpath
    )
    {
        if (head is null)
        {
            if (expectedBaseCommit is not null)
            {
                throw new GitConflictException("The branch no longer exists.");
            }

            return;
        }

        if (expectedBaseCommit is null)
        {
            if (TreeShaAt(head, WorkflowSource.NormalizeSubpath(subpath)) is not null)
            {
                throw new GitConflictException("The workflow already exists on this branch.");
            }

            return;
        }

        var baseCommit =
            repo.Lookup<Commit>(expectedBaseCommit)
            ?? throw new GitConflictException($"Base commit {expectedBaseCommit} is unknown.");
        var normalized = WorkflowSource.NormalizeSubpath(subpath);
        if (TreeShaAt(baseCommit, normalized) != TreeShaAt(head, normalized))
        {
            throw new GitConflictException("The workflow changed since it was opened.");
        }
    }

    static bool ChangedSubpath(Commit commit, string subpath)
    {
        var current = TreeShaAt(commit, subpath);
        if (current is null)
        {
            return false;
        }

        return commit.Parents.All(parent => TreeShaAt(parent, subpath) != current)
            || !commit.Parents.Any();
    }

    static string? TreeShaAt(Commit commit, string subpath) =>
        subpath.Length == 0 ? commit.Tree.Sha : commit[subpath]?.Target.Sha;

    static void Collect(Tree tree, string prefix, List<GitFile> files)
    {
        foreach (var entry in tree)
        {
            var path = prefix.Length == 0 ? entry.Name : $"{prefix}/{entry.Name}";
            switch (entry.Target)
            {
                case Blob blob:
                    using (var content = blob.GetContentStream())
                    using (var buffer = new MemoryStream())
                    {
                        content.CopyTo(buffer);
                        files.Add(new GitFile(path, buffer.ToArray()));
                    }

                    break;
                case Tree child:
                    Collect(child, path, files);
                    break;
            }
        }
    }

    static GitCommitInfo ToInfo(Commit commit) =>
        new(commit.Sha, commit.Message.TrimEnd(), commit.Author.Name, commit.Author.When);

    static Commit RequireCommit(Repository repo, string gitRef)
    {
        var branch = repo.Refs[$"refs/heads/{gitRef}"];
        var tag = repo.Refs[$"refs/tags/{gitRef}"];
        var target = (branch ?? tag)?.ResolveToDirectReference()?.Target;
        if (target is TagAnnotation annotation)
        {
            target = annotation.Target;
        }

        if (target is Commit commit)
        {
            return commit;
        }

        if (repo.Lookup<Commit>(gitRef) is { } bySha)
        {
            return bySha;
        }

        throw new GitNotFoundException($"Ref '{gitRef}' was not found.");
    }

    Task<T> Run<T>(string repository, Func<Repository, T> action)
    {
        var gate = Gates.GetOrAdd(repository, _ => new SemaphoreSlim(1, 1));
        return Task.Run(async () =>
        {
            await gate.WaitAsync();
            try
            {
                using var repo = Open(repository);
                return action(repo);
            }
            catch (LibGit2SharpException ex) when (ex is not NonFastForwardException)
            {
                throw new GitNotFoundException(ex.Message);
            }
            catch (NonFastForwardException ex)
            {
                throw new GitConflictException(ex.Message);
            }
            finally
            {
                gate.Release();
            }
        });
    }

    Repository Open(string repository)
    {
        if (IsLocalWorkingTree(repository))
        {
            // The working repo is the local cache: use it in place, with no clone/fetch.
            return new Repository(repository);
        }

        if (
            _options.InitializeMissingLocalRepositories
            && IsLocalPath(repository)
            && !Directory.Exists(repository)
        )
        {
            Directory.CreateDirectory(repository);
            Repository.Init(repository, isBare: true);
        }

        var path = CachePath(repository);
        if (!Directory.Exists(path))
        {
            Directory.CreateDirectory(path);
            Repository.Init(path, isBare: true);
        }

        var repo = new Repository(path);
        if (repo.Network.Remotes[Remote] is null)
        {
            repo.Network.Remotes.Add(Remote, repository);
        }
        else if (repo.Network.Remotes[Remote].Url != repository)
        {
            repo.Network.Remotes.Update(Remote, r => r.Url = repository);
        }

        return repo;
    }

    static bool IsLocalWorkingTree(string repository) =>
        IsLocalPath(repository)
        && Directory.Exists(repository)
        && Directory.Exists(Path.Combine(repository, ".git"));

    static bool HasRemote(Repository repo) =>
        repo.Network.Remotes[Remote] is { Url: var url } && !string.IsNullOrWhiteSpace(url);

    static bool IsLocalPath(string repository) =>
        !repository.Contains("://", StringComparison.Ordinal)
        && !repository.Contains('@', StringComparison.Ordinal);

    string CachePath(string repository)
    {
        var root =
            _options.CacheDirectory
            ?? Path.Combine(Path.GetTempPath(), "orchestraion-workflow-git");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(repository)));
        return Path.Combine(root, hash[..32]);
    }

    void Sync(Repository repo, string repository)
    {
        if (!HasRemote(repo))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (
            _options.FetchInterval > TimeSpan.Zero
            && LastFetch.TryGetValue(repository, out var last)
            && now - last < _options.FetchInterval
        )
        {
            return;
        }

        try
        {
            Commands.Fetch(
                repo,
                Remote,
                FetchRefSpecs,
                new FetchOptions { CredentialsProvider = Credentials },
                null
            );
        }
        catch (LibGit2SharpException ex)
        {
            throw new GitNotFoundException(
                $"Repository {repository} could not be fetched: {ex.Message}"
            );
        }

        LastFetch[repository] = now;
    }

    void Push(Repository repo, string repository, string commitSha, string branch)
    {
        var temp = $"refs/orchestraion/push/{Guid.NewGuid():N}";
        repo.Refs.Add(temp, commitSha);
        try
        {
            repo.Network.Push(
                repo.Network.Remotes[Remote],
                $"{temp}:refs/heads/{branch}",
                new PushOptions { CredentialsProvider = Credentials }
            );
        }
        catch (NonFastForwardException ex)
        {
            throw new GitConflictException(
                $"The branch '{branch}' of {repository} moved while committing: {ex.Message}"
            );
        }
        finally
        {
            repo.Refs.Remove(temp);
        }
    }

    LibGit2Sharp.Credentials? Credentials(
        string url,
        string? usernameFromUrl,
        SupportedCredentialTypes types
    )
    {
        var settings = _options;
        if (
            types.HasFlag(SupportedCredentialTypes.UsernamePassword)
            && !string.IsNullOrEmpty(settings.Token)
        )
        {
            return new UsernamePasswordCredentials
            {
                Username = string.IsNullOrEmpty(settings.Username)
                    ? usernameFromUrl ?? "git"
                    : settings.Username,
                Password = settings.Token,
            };
        }

        if (
            types.HasFlag(SupportedCredentialTypes.Default)
            && string.IsNullOrEmpty(settings.Token)
        )
        {
            return new DefaultCredentials();
        }

        return null;
    }

    static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new();
    static readonly ConcurrentDictionary<string, DateTimeOffset> LastFetch = new();

    readonly LibGit2ProviderOptions _options;

    /// <summary>Creates the provider from the plugin settings handed over by the host.</summary>
    [ActivatorUtilitiesConstructor]
    public LibGit2WorkflowGitProvider(WorkflowGitProviderContext context)
        : this(context.Settings.Get<LibGit2ProviderOptions>() ?? new LibGit2ProviderOptions()) { }

    public LibGit2WorkflowGitProvider(LibGit2ProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }
}
