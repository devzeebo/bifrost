using Bifrost.Projects.Aggregate;
using Bifrost.Projects.Events;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Bifrost.Projects.Commands;

public static class RestoreProjectHandler
{
    public static void Validate(RestoreProjectApi.Command command, Project? project) =>
        ProjectGuards.Exists(project, command.Id);

    [WolverinePost("/restore-project"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(RestoreProjectApi.Command command, Project project) =>
        project.IsArchived ? [new ProjectRestored()] : [];
}
