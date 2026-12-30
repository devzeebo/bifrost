using Orchestraion.Projects.Aggregate;
using Orchestraion.Projects.Events;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Projects.Commands;

public static class RenameProjectHandler
{
    public static void Validate(RenameProjectApi.Command command, Project? project)
    {
        ProjectGuards.Editable(project, command.Id);
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            throw new CommandValidationException("Name is required.");
        }
    }

    [WolverinePost("/rename-project"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(RenameProjectApi.Command command, Project project)
    {
        var name = command.Name.Trim();
        return name == project.Name ? [] : [new ProjectRenamed { Name = name }];
    }
}
