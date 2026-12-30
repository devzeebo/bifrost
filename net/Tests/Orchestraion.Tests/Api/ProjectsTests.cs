using System.Net;
using Orchestraion.Projects.Contracts;
using Shouldly;
using static Orchestraion.Tests.Api.ProjectsHttp;

namespace Orchestraion.Tests.Api;

[Collection("projects-api")]
public class ProjectsTests(ProjectsApiFactory factory)
{
    internal static async Task<Guid> CreateProject(
        HttpClient client,
        string name = "project",
        string description = ""
    )
    {
        var id = Guid.NewGuid();
        (
            await Post(client, "/create-project", new { id, name, description })
        ).ShouldBe(HttpStatusCode.NoContent);
        return id;
    }

    [Fact]
    public async Task create_round_trips_through_get_and_list()
    {
        var client = factory.CreateClient();
        var id = await CreateProject(client, " Acme ", " the platform ");

        var project = await Get<GetProjectApi.Response>(client, $"/get-project/{id}");
        project.Name.ShouldBe("Acme");
        project.Description.ShouldBe("the platform");
        project.IsArchived.ShouldBeFalse();
        project.RepositoryIds.ShouldBeEmpty();

        var list = await Get<ListProjectsApi.Response>(client, "/list-projects");
        list.Items.ShouldContain(x => x.Id == id && x.Name == "Acme" && x.RepositoryCount == 0);
    }

    [Fact]
    public async Task create_rejects_duplicate_id_and_blank_name()
    {
        var client = factory.CreateClient();
        var id = await CreateProject(client);

        (
            await Post(client, "/create-project", new { id, name = "again" })
        ).ShouldBe(HttpStatusCode.BadRequest);
        (
            await Post(client, "/create-project", new { id = Guid.NewGuid(), name = "  " })
        ).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task rename_and_change_description_update_views()
    {
        var client = factory.CreateClient();
        var id = await CreateProject(client, "old name", "old");

        (
            await Post(client, "/rename-project", new { id, name = "new name" })
        ).ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(client, "/change-project-description", new { id, description = "new" })
        ).ShouldBe(HttpStatusCode.NoContent);

        var project = await Get<GetProjectApi.Response>(client, $"/get-project/{id}");
        project.Name.ShouldBe("new name");
        project.Description.ShouldBe("new");
        var list = await Get<ListProjectsApi.Response>(client, "/list-projects");
        list.Items.Single(x => x.Id == id).Name.ShouldBe("new name");

        (
            await Post(client, "/rename-project", new { id, name = "" })
        ).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task unknown_project_is_not_found()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid();

        (await Raw(client, $"/get-project/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (
            await Post(client, "/rename-project", new { id, name = "x" })
        ).ShouldBe(HttpStatusCode.NotFound);
        (await Post(client, "/archive-project", new { id })).ShouldBe(HttpStatusCode.NotFound);
        (await Post(client, "/restore-project", new { id })).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task archive_hides_from_list_and_blocks_edits_until_restored()
    {
        var client = factory.CreateClient();
        var id = await CreateProject(client, "archivable");

        (await Post(client, "/archive-project", new { id })).ShouldBe(HttpStatusCode.NoContent);
        // Archiving again is a no-op.
        (await Post(client, "/archive-project", new { id })).ShouldBe(HttpStatusCode.NoContent);

        (await Get<GetProjectApi.Response>(client, $"/get-project/{id}")).IsArchived.ShouldBeTrue();
        (await Get<ListProjectsApi.Response>(client, "/list-projects"))
            .Items.ShouldNotContain(x => x.Id == id);
        (await Get<ListProjectsApi.Response>(client, "/list-projects", new { includeArchived = true }))
            .Items.ShouldContain(x => x.Id == id && x.IsArchived);
        (
            await Post(client, "/rename-project", new { id, name = "nope" })
        ).ShouldBe(HttpStatusCode.BadRequest);

        (await Post(client, "/restore-project", new { id })).ShouldBe(HttpStatusCode.NoContent);
        (await Get<ListProjectsApi.Response>(client, "/list-projects"))
            .Items.ShouldContain(x => x.Id == id && !x.IsArchived);
        (
            await Post(client, "/rename-project", new { id, name = "renamed" })
        ).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task link_and_unlink_repositories_are_reflected_on_both_sides()
    {
        var client = factory.CreateClient();
        var repositoryId = await ProjectRepositoryTests.Register(client);
        var first = await CreateProject(client, "first");
        var second = await CreateProject(client, "second");

        (
            await Post(client, "/link-repository", new { projectId = first, repositoryId })
        ).ShouldBe(HttpStatusCode.NoContent);
        // Linking twice is a no-op.
        (
            await Post(client, "/link-repository", new { projectId = first, repositoryId })
        ).ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(client, "/link-repository", new { projectId = second, repositoryId })
        ).ShouldBe(HttpStatusCode.NoContent);

        (await Get<GetProjectApi.Response>(client, $"/get-project/{first}"))
            .RepositoryIds.ShouldBe([repositoryId]);
        (await Get<ListProjectsApi.Response>(client, "/list-projects"))
            .Items.Single(x => x.Id == first).RepositoryCount.ShouldBe(1);
        (await Get<GetRepositoryApi.Response>(client, $"/get-repository/{repositoryId}"))
            .ProjectIds.OrderBy(x => x).ShouldBe(new[] { first, second }.OrderBy(x => x));

        (
            await Post(client, "/unlink-repository", new { projectId = first, repositoryId })
        ).ShouldBe(HttpStatusCode.NoContent);
        // Unlinking something that is not linked is a no-op.
        (
            await Post(client, "/unlink-repository", new { projectId = first, repositoryId })
        ).ShouldBe(HttpStatusCode.NoContent);

        (await Get<GetProjectApi.Response>(client, $"/get-project/{first}"))
            .RepositoryIds.ShouldBeEmpty();
        (await Get<GetRepositoryApi.Response>(client, $"/get-repository/{repositoryId}"))
            .ProjectIds.ShouldBe([second]);
    }

    [Fact]
    public async Task link_rejects_unknown_or_removed_repository_and_unknown_project()
    {
        var client = factory.CreateClient();
        var projectId = await CreateProject(client);

        (
            await Post(
                client,
                "/link-repository",
                new { projectId, repositoryId = Guid.NewGuid() }
            )
        ).ShouldBe(HttpStatusCode.BadRequest);

        var removed = await ProjectRepositoryTests.Register(client);
        (await Post(client, "/remove-repository", new { id = removed })).ShouldBe(
            HttpStatusCode.NoContent
        );
        (
            await Post(client, "/link-repository", new { projectId, repositoryId = removed })
        ).ShouldBe(HttpStatusCode.BadRequest);

        var repositoryId = await ProjectRepositoryTests.Register(client);
        (
            await Post(
                client,
                "/link-repository",
                new { projectId = Guid.NewGuid(), repositoryId }
            )
        ).ShouldBe(HttpStatusCode.NotFound);
    }
}
