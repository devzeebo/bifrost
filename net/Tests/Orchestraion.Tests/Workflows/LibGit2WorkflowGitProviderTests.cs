using Orchestraion.Workflows.Git;
using Orchestraion.Workflows.Git.LibGit2;
using LibGit2Sharp;
using Shouldly;

namespace Orchestraion.Tests.Workflows;

public sealed class LibGit2WorkflowGitProviderTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "orchestraion-git-tests-" + Guid.NewGuid().ToString("N"));
    readonly string _remote;
    readonly LibGit2WorkflowGitProvider _provider;

    public LibGit2WorkflowGitProviderTests()
    {
        _remote = Path.Combine(_root, "remote.git");
        Repository.Init(_remote, isBare: true);
        _provider = new LibGit2WorkflowGitProvider(
            new LibGit2ProviderOptions { CacheDirectory = Path.Combine(_root, "cache") }
        );
    }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    WorkflowSource Source(string subpath = "flows/one", string gitRef = "main") =>
        new(_remote, subpath, gitRef);

    static GitCommitRequest Request(
        WorkflowSource source,
        string? baseCommit,
        params (string Path, string Content)[] files
    ) =>
        new()
        {
            Source = source,
            Files = [.. files.Select(f => GitFile.Text(f.Path, f.Content))],
            Message = "update",
            Author = new GitIdentity("Tester", "tester@example.com"),
            ExpectedBaseCommit = baseCommit,
        };

    [Fact]
    public async Task commit_creates_the_branch_and_pushes_to_the_remote()
    {
        var source = Source();

        var commit = await _provider.Commit(Request(source, null, ("workflow.yaml", "name: a\n")));

        commit.Sha.Length.ShouldBe(40);
        commit.Author.ShouldBe("Tester");
        (await _provider.ResolveRef(source)).ShouldBe(commit.Sha);
        using var remote = new Repository(_remote);
        remote.Branches["main"].Tip.Sha.ShouldBe(commit.Sha);

        var files = await _provider.ReadTree(source, commit.Sha);
        files.Single().Path.ShouldBe("workflow.yaml");
        files.Single().ReadText().ShouldBe("name: a\n");
    }

    [Fact]
    public async Task commit_replaces_the_subpath_and_removes_stale_files()
    {
        var source = Source();
        var first = await _provider.Commit(
            Request(source, null, ("workflow.yaml", "v1"), ("nodes/a/spec.yaml", "x"))
        );

        var second = await _provider.Commit(Request(source, first.Sha, ("workflow.yaml", "v2")));

        second.Sha.ShouldNotBe(first.Sha);
        (await _provider.ReadTree(source, second.Sha)).Select(f => f.Path).ShouldBe(["workflow.yaml"]);
        (await _provider.ReadTree(source, first.Sha)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task commit_without_changes_returns_the_existing_commit()
    {
        var source = Source();
        var first = await _provider.Commit(Request(source, null, ("workflow.yaml", "same")));

        var again = await _provider.Commit(Request(source, first.Sha, ("workflow.yaml", "same")));

        again.Sha.ShouldBe(first.Sha);
    }

    [Fact]
    public async Task commit_rejects_when_the_subpath_changed_since_the_base()
    {
        var source = Source();
        var first = await _provider.Commit(Request(source, null, ("workflow.yaml", "v1")));
        await _provider.Commit(Request(source, first.Sha, ("workflow.yaml", "v2")));

        await Should.ThrowAsync<GitConflictException>(
            () => _provider.Commit(Request(source, first.Sha, ("workflow.yaml", "mine")))
        );
        await Should.ThrowAsync<GitConflictException>(
            () => _provider.Commit(Request(source, null, ("workflow.yaml", "again")))
        );
    }

    [Fact]
    public async Task commit_ignores_unrelated_changes_elsewhere_on_the_branch()
    {
        var one = Source("flows/one");
        var two = Source("flows/two");
        var first = await _provider.Commit(Request(one, null, ("workflow.yaml", "one-v1")));
        await _provider.Commit(Request(two, null, ("workflow.yaml", "two-v1")));

        var next = await _provider.Commit(Request(one, first.Sha, ("workflow.yaml", "one-v2")));

        (await _provider.ReadTree(one, next.Sha)).Single().ReadText().ShouldBe("one-v2");
        (await _provider.ReadTree(two, next.Sha)).Single().ReadText().ShouldBe("two-v1");
    }

    [Fact]
    public async Task list_commits_returns_only_commits_touching_the_subpath()
    {
        var one = Source("flows/one");
        var two = Source("flows/two");
        var a = await _provider.Commit(Request(one, null, ("workflow.yaml", "1")));
        await _provider.Commit(Request(two, null, ("workflow.yaml", "other")));
        var b = await _provider.Commit(Request(one, a.Sha, ("workflow.yaml", "2")));
        var c = await _provider.Commit(Request(one, b.Sha, ("workflow.yaml", "3")));

        var newest = await _provider.ListCommits(one, null);
        newest.Select(x => x.Sha).ShouldBe([c.Sha]);

        var since = await _provider.ListCommits(one, a.Sha);
        since.Select(x => x.Sha).ShouldBe([b.Sha, c.Sha]);

        (await _provider.ListCommits(one, c.Sha)).ShouldBeEmpty();
    }

    [Fact]
    public async Task reads_pick_up_commits_pushed_by_someone_else()
    {
        var source = Source();
        var first = await _provider.Commit(Request(source, null, ("workflow.yaml", "v1")));

        // Another clone pushes a new commit straight to the remote.
        var other = Path.Combine(_root, "other");
        Repository.Clone(_remote, other);
        using (var clone = new Repository(other))
        {
            File.WriteAllText(Path.Combine(other, "flows", "one", "workflow.yaml"), "v2-external");
            Commands.Stage(clone, "*");
            var sig = new Signature("Ext", "ext@example.com", DateTimeOffset.UtcNow);
            clone.Commit("external", sig, sig);
            clone.Network.Push(clone.Branches["main"] ?? clone.Branches["master"]);
        }

        var commits = await _provider.ListCommits(source, first.Sha);
        commits.Single().Message.ShouldBe("external");
        (await _provider.ReadTree(source, commits.Single().Sha)).Single().ReadText().ShouldBe("v2-external");
    }

    [Fact]
    public async Task resolves_tags_and_reports_missing_refs()
    {
        var source = Source();
        var commit = await _provider.Commit(Request(source, null, ("workflow.yaml", "v1")));
        using (var remote = new Repository(_remote))
        {
            remote.ApplyTag("v1.0", commit.Sha);
        }

        (await _provider.ResolveRef(Source(gitRef: "v1.0"))).ShouldBe(commit.Sha);
        await Should.ThrowAsync<GitNotFoundException>(() => _provider.ResolveRef(Source(gitRef: "nope")));
        await Should.ThrowAsync<GitNotFoundException>(
            () => _provider.ReadTree(Source("missing/dir"), commit.Sha)
        );
    }

    [Fact]
    public async Task initializes_missing_local_repositories_when_enabled()
    {
        var provider = new LibGit2WorkflowGitProvider(
            new LibGit2ProviderOptions
            {
                CacheDirectory = Path.Combine(_root, "cache2"),
                InitializeMissingLocalRepositories = true,
            }
        );
        var source = new WorkflowSource(Path.Combine(_root, "fresh.git"), "w", "main");

        var commit = await provider.Commit(Request(source, null, ("workflow.yaml", "hi")));

        (await provider.ResolveRef(source)).ShouldBe(commit.Sha);
        await Should.ThrowAsync<GitNotFoundException>(
            () => _provider.ResolveRef(new WorkflowSource(Path.Combine(_root, "absent.git"), "w", "main"))
        );
    }

    [Fact]
    public async Task working_tree_local_repository_commits_in_place_and_checks_out()
    {
        var workingTree = Path.Combine(_root, "git-clone-branch");
        Repository.Init(workingTree, isBare: false);
        var source = new WorkflowSource(workingTree, "", "main");

        var commit = await _provider.Commit(
            Request(source, null, ("workflow.yaml", "name: a\n"), ("nodes/n/0/spec.yaml", "x"))
        );

        (await _provider.ResolveRef(source)).ShouldBe(commit.Sha);
        var paths = await _provider.ReadTree(source, commit.Sha);
        paths.Select(f => f.Path).ToList()
            .ShouldBe(["nodes/n/0/spec.yaml", "workflow.yaml"]);

        // The checked-out working tree is updated in place, with no remote configured.
        File.ReadAllText(Path.Combine(workingTree, "workflow.yaml")).ShouldBe("name: a\n");
        File.ReadAllText(Path.Combine(workingTree, "nodes", "n", "0", "spec.yaml")).ShouldBe("x");
        using var repo = new Repository(workingTree);
        repo.Network.Remotes.ShouldBeEmpty();
    }
}
