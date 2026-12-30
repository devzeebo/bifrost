extern alias Workflows;

using System.Net;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Git;
using Shouldly;
using Codec = Workflows::Orchestraion.Workflows.Content.WorkflowDirectoryCodec;

namespace Orchestraion.Tests.Api;

public partial class WorkflowTests
{
    async Task<HttpResponseMessage> CreateWithSource(HttpClient client, Guid workflowId, object source)
    {
        var entryOut = Guid.NewGuid();
        var nodeIn = Guid.NewGuid();
        return await Post(
            client,
            "/create-workflow",
            new
            {
                id = workflowId,
                source,
                name = "project repo",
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
        );
    }

    [Fact]
    public async Task create_resolves_repository_id_to_registered_url_and_default_branch()
    {
        var client = _factory.CreateClient();
        var repositoryId = Guid.NewGuid();
        var url = $"memory://registered/{repositoryId}";
        _factory.WorkItemBus.SeedRepository(repositoryId, url, "trunk");
        var workflowId = Guid.NewGuid();

        (
            await CreateWithSource(
                client,
                workflowId,
                new { repositoryId, subpath = $"workflows/{workflowId}" }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var versions = await Versions(client, workflowId);
        versions.Source.Repository.ShouldBe(url);
        versions.Source.RepositoryId.ShouldBe(repositoryId);
        versions.Source.Ref.ShouldBe("trunk");
        versions.Items.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task create_keeps_explicit_ref_when_repository_id_is_given()
    {
        var client = _factory.CreateClient();
        var repositoryId = Guid.NewGuid();
        _factory.WorkItemBus.SeedRepository(
            repositoryId,
            $"memory://registered/{repositoryId}",
            "trunk"
        );
        var workflowId = Guid.NewGuid();

        (
            await CreateWithSource(
                client,
                workflowId,
                new
                {
                    repositoryId,
                    subpath = $"workflows/{workflowId}",
                    @ref = "release",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var versions = await Versions(client, workflowId);
        versions.Source.Ref.ShouldBe("release");
    }

    [Fact]
    public async Task create_rejects_unknown_repository_id()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();

        var response = await CreateWithSource(
            client,
            workflowId,
            new { repositoryId = Guid.NewGuid(), subpath = $"workflows/{workflowId}" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("does not exist");
    }

    [Fact]
    public async Task set_source_resolves_repository_id()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateStartable(client, workflowId, "move to registered repo");

        var repositoryId = Guid.NewGuid();
        var url = $"memory://registered/{repositoryId}";
        _factory.WorkItemBus.SeedRepository(repositoryId, url);
        var target = new WorkflowSource(url, $"workflows/{workflowId}", "main");
        _factory.Git.CommitExternally(
            target,
            Codec.Write("moved to registered repo", [WorkItemInputDefaults.CreateNode()], [])
        );

        (
            await Post(
                client,
                "/set-workflow-source",
                new
                {
                    id = workflowId,
                    source = new { repositoryId, subpath = target.Subpath },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var versions = await Versions(client, workflowId);
        versions.Source.Repository.ShouldBe(url);
        versions.Source.RepositoryId.ShouldBe(repositoryId);
        versions.Items.Count.ShouldBe(2);
    }
}
