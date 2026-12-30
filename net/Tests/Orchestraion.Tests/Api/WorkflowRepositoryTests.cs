extern alias Workflows;

using System.Net;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Git;
using Shouldly;
using Codec = Workflows::Orchestraion.Workflows.Content.WorkflowDirectoryCodec;

namespace Orchestraion.Tests.Api;

public partial class WorkflowTests
{
    static WorkflowSource DefaultSource(Guid workflowId) =>
        new("memory://workflows", $"workflows/{workflowId}", "main");

    static async Task<ListWorkflowVersionsApi.Response> Versions(HttpClient client, Guid id) =>
        (await Query<ListWorkflowVersionsApi.Response>(client, $"/list-workflow-versions/{id}"))!;

    static async Task<Guid> CreateStartable(HttpClient client, Guid workflowId, string name)
    {
        var entryOut = Guid.NewGuid();
        var nodeIn = Guid.NewGuid();
        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name,
                    nodes = new object[]
                    {
                        EntryNode(outputId: entryOut),
                        Node(
                            Guid.NewGuid(),
                            "script",
                            inputs: [Port(nodeIn, "in", new { type = "object" })],
                            outputs: []
                        ),
                    },
                    connections = new[]
                    {
                        new
                        {
                            id = Guid.NewGuid(),
                            outputPortId = entryOut,
                            inputPortId = nodeIn,
                        },
                    },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return nodeIn;
    }

    [Fact]
    public async Task create_commits_yaml_to_repository_and_records_unpublished_version()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateStartable(client, workflowId, "in repo");

        var files = await _factory.Git.ReadTree(
            DefaultSource(workflowId),
            await _factory.Git.ResolveRef(DefaultSource(workflowId))
        );
        files.Select(f => f.Path).ShouldContain("workflow.yaml");
        files.Select(f => f.Path).ShouldContain(p => p.EndsWith("/body.mjs"));
        files.Single(f => f.Path == "workflow.yaml").ReadText().ShouldContain("name: in repo");

        var versions = await Versions(client, workflowId);
        versions.Source.Repository.ShouldBe("memory://workflows");
        versions.Source.Subpath.ShouldBe($"workflows/{workflowId}");
        var version = versions.Items.ShouldHaveSingleItem();
        version.Version.ShouldBe(1);
        version.IsHead.ShouldBeTrue();
        version.IsPublished.ShouldBeFalse();

        var list = await Query<ListWorkflowsApi.Response>(client, "/list-workflows");
        var item = list!.Items.Single(x => x.Id == workflowId);
        item.HasUnpublishedChanges.ShouldBeTrue();
        item.PublishedVersion.ShouldBeNull();
    }

    [Fact]
    public async Task get_defaults_to_published_version_and_head_is_available_by_ref()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateStartable(client, workflowId, "v1 name");
        await Publish(client, workflowId);

        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "v2 name",
                    expectedVersion = 1L,
                    message = "rename",
                    nodes = new[] { EntryNode() },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var published = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        published!.Name.ShouldBe("v1 name");
        published.Version.ShouldBe(1);
        published.IsPublished.ShouldBeTrue();
        published.CommitSha.ShouldNotBeNullOrEmpty();

        var head = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}/head");
        head!.Name.ShouldBe("v2 name");
        head.Version.ShouldBe(2);
        head.IsPublished.ShouldBeFalse();

        var bySha = await Query<GetWorkflowApi.Response>(
            client,
            $"/get-workflow/{workflowId}/{published.CommitSha}"
        );
        bySha!.Version.ShouldBe(1);

        var versions = await Versions(client, workflowId);
        versions.Items.Select(x => x.Version).ShouldBe([2L, 1L]);
        versions.Items[0].Message.ShouldBe("rename");

        var list = await Query<ListWorkflowsApi.Response>(client, "/list-workflows");
        var item = list!.Items.Single(x => x.Id == workflowId);
        item.PublishedVersion.ShouldBe(1);
        item.HeadVersion.ShouldBe(2);
        item.HasUnpublishedChanges.ShouldBeTrue();

        await Publish(client, workflowId, "2");
        (await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}"))!
            .Name.ShouldBe("v2 name");
        var after = await Query<ListWorkflowsApi.Response>(client, "/list-workflows");
        after!.Items.Single(x => x.Id == workflowId).HasUnpublishedChanges.ShouldBeFalse();
    }

    [Fact]
    public async Task attached_work_items_run_the_published_version_not_head()
    {
        var client = _factory.CreateClient();
        _factory.WorkItemBus.Clear();
        var workflowId = Guid.NewGuid();
        await CreateStartable(client, workflowId, "runs v1");
        await Publish(client, workflowId);

        // v2 (head) is not startable: its entry node is not connected to anything.
        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "broken head",
                    expectedVersion = 1L,
                    nodes = new[] { EntryNode() },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(
                client,
                "/create-attached-work-item",
                new
                {
                    workItemId = Guid.NewGuid(),
                    workflowId,
                    data = new { a = 1 },
                    status = "pending",
                    actor = "tester",
                    reason = "attach",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task attach_requires_a_published_version()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateStartable(client, workflowId, "never published");

        var response = await Post(
            client,
            "/create-attached-work-item",
            new
            {
                workItemId = Guid.NewGuid(),
                workflowId,
                data = new { a = 1 },
                status = "pending",
                actor = "tester",
                reason = "attach",
            }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("no published version");
    }

    [Fact]
    public async Task sync_records_external_commits_as_unpublished_versions()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateStartable(client, workflowId, "before");
        await Publish(client, workflowId);

        var source = DefaultSource(workflowId);
        var current = await _factory.Git.ReadTree(source, await _factory.Git.ResolveRef(source));
        var edited = Codec.Read(current) with { Name = "edited externally" };
        _factory.Git.CommitExternally(
            source,
            Codec.Write(edited.Name, edited.Nodes, edited.Connections),
            "edit outside orchestraion"
        );

        (await Post(client, "/sync-workflow", new { id = workflowId })).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        // Syncing again is a no-op.
        (await Post(client, "/sync-workflow", new { id = workflowId })).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );

        var versions = await Versions(client, workflowId);
        versions.Items.Count.ShouldBe(2);
        versions.Items[0].Message.ShouldBe("edit outside orchestraion");
        versions.Items[0].Name.ShouldBe("edited externally");
        versions.Items[0].IsPublished.ShouldBeFalse();
        versions.Items[1].IsPublished.ShouldBeTrue();

        (await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}"))!
            .Name.ShouldBe("before");
    }

    [Fact]
    public async Task save_conflicts_when_repository_changed_outside_orchestraion()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateStartable(client, workflowId, "original");

        var source = DefaultSource(workflowId);
        var current = await _factory.Git.ReadTree(source, await _factory.Git.ResolveRef(source));
        var edited = Codec.Read(current) with { Name = "someone else" };
        _factory.Git.CommitExternally(
            source,
            Codec.Write(edited.Name, edited.Nodes, edited.Connections)
        );

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "mine",
                expectedVersion = 1L,
                nodes = new[] { EntryNode() },
            }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Overwrite wins and is recorded on top of the external commit.
        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "mine",
                    expectedVersion = 1L,
                    overwrite = true,
                    nodes = new[] { EntryNode() },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var versions = await Versions(client, workflowId);
        versions.Items.Select(x => x.Version).ShouldBe([3L, 2L, 1L]);
    }

    [Fact]
    public async Task create_registers_an_existing_workflow_directory()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var source = new WorkflowSource("memory://other", "flows/existing", "release");
        var entry = WorkItemInputDefaults.CreateNode();
        _factory.Git.CommitExternally(
            source,
            Codec.Write("from the repo", [entry], [])
        );

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = new
                    {
                        repository = source.Repository,
                        subpath = source.Subpath,
                        @ref = source.Ref,
                    },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got!.Name.ShouldBe("from the repo");
        got.Source.Ref.ShouldBe("release");
        got.Version.ShouldBe(1);

        var missing = await Post(
            client,
            "/create-workflow",
            new
            {
                id = Guid.NewGuid(),
                source = new { repository = source.Repository, subpath = "flows/nope", @ref = "release" },
            }
        );
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task set_source_repoints_the_workflow_and_records_a_version()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateStartable(client, workflowId, "moving");

        var target = new WorkflowSource("memory://elsewhere", "moved", "main");
        _factory.Git.CommitExternally(target, Codec.Write("moved copy", [WorkItemInputDefaults.CreateNode()], []));

        (
            await Post(
                client,
                "/set-workflow-source",
                new
                {
                    id = workflowId,
                    source = new
                    {
                        repository = target.Repository,
                        subpath = target.Subpath,
                        @ref = target.Ref,
                    },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var versions = await Versions(client, workflowId);
        versions.Source.Repository.ShouldBe("memory://elsewhere");
        versions.Items.Count.ShouldBe(2);
        var head = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}/head");
        head!.Name.ShouldBe("moved copy");
        // The earlier version still reads from its original location.
        var first = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}/1");
        first!.Name.ShouldBe("moving");
    }

    [Fact]
    public async Task publish_rejects_unknown_version()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateStartable(client, workflowId, "x");
        var response = await Post(
            client,
            "/publish-workflow-version",
            new { id = workflowId, versionId = Guid.NewGuid() }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task create_without_a_source_is_rejected()
    {
        var response = await Post(
            _factory.CreateClient(),
            "/create-workflow",
            new
            {
                id = Guid.NewGuid(),
                name = "no source",
                nodes = new[] { EntryNode() },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
