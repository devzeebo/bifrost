using System.Net;
using Orchestraion.Projects.Contracts;
using Shouldly;
using static Orchestraion.Tests.Api.ProjectsHttp;

namespace Orchestraion.Tests.Api;

[Collection("projects-api")]
public class ProjectRepositoryTests(ProjectsApiFactory factory)
{
    internal static async Task<Guid> Register(
        HttpClient client,
        string? url = null,
        string name = "repo",
        string defaultBranch = "main"
    )
    {
        var id = Guid.NewGuid();
        (
            await Post(
                client,
                "/register-repository",
                new
                {
                    id,
                    name,
                    url = url ?? $"https://git.example.com/{id}.git",
                    defaultBranch,
                }
            )
        ).ShouldBe(HttpStatusCode.NoContent);
        return id;
    }

    [Fact]
    public async Task register_round_trips_through_get_and_list()
    {
        var client = factory.CreateClient();
        var id = await Register(client, url: "https://git.example.com/a.git/ ", name: " Alpha ", defaultBranch: "trunk");

        var repository = await Get<GetRepositoryApi.Response>(client, $"/get-repository/{id}");
        repository.Name.ShouldBe("Alpha");
        repository.Url.ShouldBe("https://git.example.com/a.git");
        repository.DefaultBranch.ShouldBe("trunk");
        repository.ProjectIds.ShouldBeEmpty();

        var list = await Get<ListRepositoriesApi.Response>(client, "/list-repositories");
        list.Items.ShouldContain(x => x.Id == id && x.Name == "Alpha");
    }

    [Fact]
    public async Task register_rejects_duplicate_url()
    {
        var client = factory.CreateClient();
        var url = $"https://git.example.com/{Guid.NewGuid()}.git";
        await Register(client, url);

        (
            await Post(
                client,
                "/register-repository",
                new
                {
                    id = Guid.NewGuid(),
                    name = "dup",
                    url = url + "/",
                    defaultBranch = "main",
                }
            )
        ).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task register_rejects_duplicate_id_and_blank_fields()
    {
        var client = factory.CreateClient();
        var id = await Register(client);

        (
            await Post(
                client,
                "/register-repository",
                new
                {
                    id,
                    name = "again",
                    url = "https://git.example.com/other.git",
                    defaultBranch = "main",
                }
            )
        ).ShouldBe(HttpStatusCode.BadRequest);

        (
            await Post(
                client,
                "/register-repository",
                new
                {
                    id = Guid.NewGuid(),
                    name = " ",
                    url = "https://git.example.com/blank.git",
                    defaultBranch = "main",
                }
            )
        ).ShouldBe(HttpStatusCode.BadRequest);

        (
            await Post(
                client,
                "/register-repository",
                new
                {
                    id = Guid.NewGuid(),
                    name = "no url",
                    url = "",
                    defaultBranch = "main",
                }
            )
        ).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task update_changes_fields_and_releases_the_old_url()
    {
        var client = factory.CreateClient();
        var oldUrl = $"https://git.example.com/{Guid.NewGuid()}.git";
        var newUrl = $"https://git.example.com/{Guid.NewGuid()}.git";
        var id = await Register(client, oldUrl, "before");

        (
            await Post(
                client,
                "/update-repository",
                new
                {
                    id,
                    name = "after",
                    url = newUrl,
                    defaultBranch = "develop",
                }
            )
        ).ShouldBe(HttpStatusCode.NoContent);

        var repository = await Get<GetRepositoryApi.Response>(client, $"/get-repository/{id}");
        repository.Name.ShouldBe("after");
        repository.Url.ShouldBe(newUrl);
        repository.DefaultBranch.ShouldBe("develop");

        // The old URL is free again; the new one is taken.
        await Register(client, oldUrl);
        (
            await Post(
                client,
                "/register-repository",
                new
                {
                    id = Guid.NewGuid(),
                    name = "clash",
                    url = newUrl,
                    defaultBranch = "main",
                }
            )
        ).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task update_rejects_url_owned_by_another_repository_but_allows_keeping_its_own()
    {
        var client = factory.CreateClient();
        var firstUrl = $"https://git.example.com/{Guid.NewGuid()}.git";
        await Register(client, firstUrl);
        var secondUrl = $"https://git.example.com/{Guid.NewGuid()}.git";
        var second = await Register(client, secondUrl);

        (
            await Post(
                client,
                "/update-repository",
                new
                {
                    id = second,
                    name = "second",
                    url = firstUrl,
                    defaultBranch = "main",
                }
            )
        ).ShouldBe(HttpStatusCode.BadRequest);

        (
            await Post(
                client,
                "/update-repository",
                new
                {
                    id = second,
                    name = "renamed",
                    url = secondUrl,
                    defaultBranch = "main",
                }
            )
        ).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task unknown_repository_is_not_found()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid();

        (await Raw(client, $"/get-repository/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (
            await Post(
                client,
                "/update-repository",
                new
                {
                    id,
                    name = "x",
                    url = "https://git.example.com/x.git",
                    defaultBranch = "main",
                }
            )
        ).ShouldBe(HttpStatusCode.NotFound);
        (await Post(client, "/remove-repository", new { id })).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task remove_hides_the_repository_and_frees_its_url()
    {
        var client = factory.CreateClient();
        var url = $"https://git.example.com/{Guid.NewGuid()}.git";
        var id = await Register(client, url);

        (await Post(client, "/remove-repository", new { id })).ShouldBe(HttpStatusCode.NoContent);

        (await Raw(client, $"/get-repository/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var list = await Get<ListRepositoriesApi.Response>(client, "/list-repositories");
        list.Items.ShouldNotContain(x => x.Id == id);
        (await Post(client, "/remove-repository", new { id })).ShouldBe(HttpStatusCode.NotFound);
        await Register(client, url);
    }

    [Fact]
    public async Task remove_is_rejected_while_a_project_links_the_repository()
    {
        var client = factory.CreateClient();
        var repositoryId = await Register(client);
        var projectId = await ProjectsTests.CreateProject(client, "linked");
        (
            await Post(client, "/link-repository", new { projectId, repositoryId })
        ).ShouldBe(HttpStatusCode.NoContent);

        (await Post(client, "/remove-repository", new { id = repositoryId })).ShouldBe(
            HttpStatusCode.BadRequest
        );

        (
            await Post(client, "/unlink-repository", new { projectId, repositoryId })
        ).ShouldBe(HttpStatusCode.NoContent);
        (await Post(client, "/remove-repository", new { id = repositoryId })).ShouldBe(
            HttpStatusCode.NoContent
        );
    }
}
