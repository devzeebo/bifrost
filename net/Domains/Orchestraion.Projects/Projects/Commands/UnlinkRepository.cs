using Orchestraion.Projects.Aggregate;
using Orchestraion.Projects.Events;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Projects.Commands;

public static class UnlinkRepositoryHandler
{
    public static void Validate(UnlinkRepositoryApi.Command command, Project? project) =>
        ProjectGuards.Editable(project, command.ProjectId);

    [WolverinePost("/unlink-repository"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(UnlinkRepositoryApi.Command command, Project project) =>
        project.HasRepository(command.RepositoryId)
            ?
            [
                new RepositoryUnlinked
                {
                    ProjectId = project.Id,
                    RepositoryId = command.RepositoryId,
                },
            ]
            : [];
}
