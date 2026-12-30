extern alias Workflows;

using System.Text.Json.Nodes;
using Orchestraion.Tests.Api;
using Shouldly;
using RepositoryInputExpansion = Workflows::Orchestraion.Workflows.Execution.RepositoryInputExpansion;

namespace Orchestraion.Tests.Workflows;

public class RepositoryInputExpansionTests
{
    [Fact]
    public async Task expands_repository_uuid_to_registered_object()
    {
        var bus = new RecordingWorkItemBus();
        var repositoryId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        bus.SeedRepository(repositoryId, "https://git.example.com/app.git", "trunk");

        var data = JsonNode.Parse(
            $$"""
            { "repo": "{{repositoryId}}" }
            """
        );

        var expanded = await RepositoryInputExpansion.Expand(data, "{repo:Repository}", bus);

        expanded.ShouldNotBeNull();
        var repo = expanded!["repo"]!.AsObject();
        repo["id"]!.GetValue<string>().ShouldBe(repositoryId.ToString("D"));
        repo["url"]!.GetValue<string>().ShouldBe("https://git.example.com/app.git");
        repo["defaultBranch"]!.GetValue<string>().ShouldBe("trunk");
        repo["name"]!.GetValue<string>().ShouldBe("https://git.example.com/app.git");

        // Original storage clone is unchanged.
        data!["repo"]!.GetValue<string>().ShouldBe(repositoryId.ToString("D"));
    }

    [Fact]
    public async Task leaves_null_for_nullable_repository()
    {
        var bus = new RecordingWorkItemBus();
        var data = JsonNode.Parse("""{ "repo": null }""");

        var expanded = await RepositoryInputExpansion.Expand(data, "{repo:Repository|null}", bus);

        expanded!["repo"].ShouldBeNull();
    }

    [Fact]
    public async Task fails_when_repository_is_missing()
    {
        var bus = new RecordingWorkItemBus();
        var data = JsonNode.Parse(
            """{ "repo": "11111111-1111-1111-1111-111111111111" }"""
        );

        var error = await Should.ThrowAsync<Exception>(() =>
            RepositoryInputExpansion.Expand(data, "{repo:Repository}", bus)
        );
        error.GetType().Name.ShouldBe("CommandValidationException");
        error.Message.ShouldContain("does not exist");
    }
}
