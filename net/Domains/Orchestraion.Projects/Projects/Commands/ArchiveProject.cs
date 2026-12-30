using Orchestraion.Projects.Aggregate;
using Orchestraion.Projects.Events;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Projects.Commands;

public static class ArchiveProjectHandler
{
    public static void Validate(ArchiveProjectApi.Command command, Project? project) =>
        ProjectGuards.Exists(project, command.Id);

    [WolverinePost("/archive-project"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(ArchiveProjectApi.Command command, Project project) =>
        project.IsArchived ? [] : [new ProjectArchived()];
}
