using Orchestraion.Projects.Aggregate;
using Orchestraion.Projects.Events;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Projects.Commands;

public static class ChangeProjectDescriptionHandler
{
    public static void Validate(ChangeProjectDescriptionApi.Command command, Project? project) =>
        ProjectGuards.Editable(project, command.Id);

    [WolverinePost("/change-project-description"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(
        ChangeProjectDescriptionApi.Command command,
        Project project
    )
    {
        var description = command.Description?.Trim() ?? "";
        return description == project.Description
            ? []
            : [new ProjectDescriptionChanged { Description = description }];
    }
}
