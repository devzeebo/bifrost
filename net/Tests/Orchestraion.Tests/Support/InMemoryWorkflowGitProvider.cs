using Orchestraion.Workflows.Git;

namespace Orchestraion.Tests.Support;

/// <summary>In-memory <see cref="IWorkflowGitProvider"/> with branch history, for tests.</summary>
public sealed class InMemoryWorkflowGitProvider : IWorkflowGitProvider
{
    sealed record StoredCommit(
        GitCommitInfo Info,
        string? Parent,
        IReadOnlyDictionary<string, byte[]> Tree
    );

    readonly object _gate = new();
    readonly Dictionary<string, StoredCommit> _commits = new();
    readonly Dictionary<(string Repository, string Ref), string> _refs = new();
    int _counter;

    public Task<string> ResolveRef(WorkflowSource source, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(Head(source));
        }
    }

    public Task<IReadOnlyList<GitCommitInfo>> ListCommits(
        WorkflowSource source,
        string? sinceCommit,
        CancellationToken cancellationToken = default
    )
    {
        lock (_gate)
        {
            var subpath = WorkflowSource.NormalizeSubpath(source.Subpath);
            var chain = new List<StoredCommit>();
            for (var sha = Head(source); sha is not null; sha = _commits[sha].Parent)
            {
                if (sha == sinceCommit)
                {
                    break;
                }

                chain.Add(_commits[sha]);
            }

            var touching = chain
                .Where(commit => Changed(commit, subpath))
                .Select(commit => commit.Info)
                .ToList();
            if (sinceCommit is null && touching.Count > 1)
            {
                touching = [touching[0]];
            }

            touching.Reverse();
            return Task.FromResult<IReadOnlyList<GitCommitInfo>>(touching);
        }
    }

    public Task<IReadOnlyList<GitFile>> ReadTree(
        WorkflowSource source,
        string commit,
        CancellationToken cancellationToken = default
    )
    {
        lock (_gate)
        {
            if (!_commits.TryGetValue(commit, out var stored))
            {
                throw new GitNotFoundException($"Commit {commit} was not found.");
            }

            var files = Subtree(stored, WorkflowSource.NormalizeSubpath(source.Subpath));
            if (files.Count == 0)
            {
                throw new GitNotFoundException($"Path '{source.Subpath}' was not found.");
            }

            return Task.FromResult<IReadOnlyList<GitFile>>(
                [.. files.Select(f => new GitFile(f.Key, f.Value))]
            );
        }
    }

    public Task<GitCommitInfo> Commit(
        GitCommitRequest request,
        CancellationToken cancellationToken = default
    )
    {
        lock (_gate)
        {
            var source = request.Source.Normalize();
            var key = (source.Repository, source.Ref);
            _refs.TryGetValue(key, out var head);
            var headCommit = head is null ? null : _commits[head];

            if (request.ExpectedBaseCommit is null)
            {
                if (headCommit is not null && Subtree(headCommit, source.Subpath).Count > 0)
                {
                    throw new GitConflictException("The workflow already exists on this branch.");
                }
            }
            else
            {
                var baseCommit = _commits[request.ExpectedBaseCommit];
                if (headCommit is null || !SameSubtree(baseCommit, headCommit, source.Subpath))
                {
                    throw new GitConflictException("The workflow changed since it was opened.");
                }
            }

            var tree = new Dictionary<string, byte[]>();
            var prefix = source.Subpath.Length == 0 ? "" : source.Subpath + "/";
            foreach (var entry in headCommit?.Tree ?? new Dictionary<string, byte[]>())
            {
                if (prefix.Length == 0 || !entry.Key.StartsWith(prefix, StringComparison.Ordinal))
                {
                    tree[entry.Key] = entry.Value;
                }
            }

            foreach (var file in request.Files)
            {
                tree[prefix + file.Path] = file.Content;
            }

            if (headCommit is not null && SameTree(headCommit.Tree, tree))
            {
                var latest = Latest(headCommit, source.Subpath);
                return Task.FromResult(latest.Info);
            }

            var sha = NextSha();
            var info = new GitCommitInfo(
                sha,
                request.Message,
                request.Author.Name,
                DateTimeOffset.UtcNow.AddSeconds(_counter)
            );
            _commits[sha] = new StoredCommit(info, head, tree);
            _refs[key] = sha;
            return Task.FromResult(info);
        }
    }

    /// <summary>Simulates a commit made outside OrchestrAIon.</summary>
    public GitCommitInfo CommitExternally(
        WorkflowSource source,
        IReadOnlyList<GitFile> files,
        string message = "external edit"
    )
    {
        var normalized = source.Normalize();
        string? baseCommit = null;
        lock (_gate)
        {
            if (_refs.TryGetValue((normalized.Repository, normalized.Ref), out var head))
            {
                baseCommit = Latest(_commits[head], normalized.Subpath).Info.Sha;
            }
        }

        return Commit(
                new GitCommitRequest
                {
                    Source = normalized,
                    Files = files,
                    Message = message,
                    Author = new GitIdentity("external", "external@example.com"),
                    ExpectedBaseCommit = baseCommit is not null
                        && HasPath(normalized, baseCommit)
                        ? baseCommit
                        : null,
                }
            )
            .GetAwaiter()
            .GetResult();
    }

    bool HasPath(WorkflowSource source, string commit)
    {
        lock (_gate)
        {
            return Subtree(_commits[commit], source.Subpath).Count > 0;
        }
    }

    string Head(WorkflowSource source) =>
        _refs.TryGetValue((source.Repository, source.Ref), out var sha)
            ? sha
            : throw new GitNotFoundException($"Ref '{source.Ref}' was not found.");

    StoredCommit Latest(StoredCommit from, string subpath)
    {
        for (var current = from; ; current = _commits[current.Parent!])
        {
            if (Changed(current, subpath))
            {
                return current;
            }

            if (current.Parent is null)
            {
                return from;
            }
        }
    }

    bool Changed(StoredCommit commit, string subpath)
    {
        var current = Subtree(commit, subpath);
        if (current.Count == 0)
        {
            return false;
        }

        return commit.Parent is null || !SameSubtree(_commits[commit.Parent], commit, subpath);
    }

    static bool SameSubtree(StoredCommit a, StoredCommit b, string subpath) =>
        SameTree(Subtree(a, subpath), Subtree(b, subpath));

    static bool SameTree(
        IReadOnlyDictionary<string, byte[]> a,
        IReadOnlyDictionary<string, byte[]> b
    ) =>
        a.Count == b.Count
        && a.All(entry => b.TryGetValue(entry.Key, out var other) && other.SequenceEqual(entry.Value));

    static Dictionary<string, byte[]> Subtree(StoredCommit commit, string subpath)
    {
        var prefix = subpath.Length == 0 ? "" : subpath + "/";
        return commit
            .Tree.Where(entry => entry.Key.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(entry => entry.Key[prefix.Length..], entry => entry.Value);
    }

    string NextSha() => (++_counter).ToString("x40");
}
