using Orchestraion.Projects.Aggregate;
using Orchestraion.Projects.Events;
using Orchestraion.Repositories.Projections;
using Marten;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Projects.Commands;

public static class LinkRepositoryHandler
{
    public static async Task Validate(
        LinkRepositoryApi.Command command,
        Project? project,
        IQuerySession session
    )
    {
        ProjectGuards.Editable(project, command.ProjectId);

        var repository = await session.LoadAsync<RepositoryView.Model>(command.RepositoryId);
        if (repository is null or { IsRemoved: true })
        {
            throw new CommandValidationException($"Repository {command.RepositoryId} not found.");
        }
    }

    [WolverinePost("/link-repository"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(LinkRepositoryApi.Command command, Project project) =>
        project.HasRepository(command.RepositoryId)
            ? []
            :
            [
                new RepositoryLinked
                {
                    ProjectId = project.Id,
                    RepositoryId = command.RepositoryId,
                },
            ];
}
