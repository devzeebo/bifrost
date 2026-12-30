using Orchestraion.Projects.Aggregate;
using Orchestraion.Projects.Events;
using Orchestraion.Projects.Projections;
using Marten;
using Wolverine.Marten;

namespace Orchestraion.Projects.Commands;

public static class CreateProjectHandler
{
    public static async Task Validate(CreateProjectApi.Command command, IQuerySession session)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            throw new CommandValidationException("Name is required.");
        }

        if (await session.LoadAsync<ProjectView.Model>(command.Id) is not null)
        {
            throw new CommandValidationException($"Project {command.Id} already exists.");
        }
    }

    [WolverinePost("/create-project"), EmptyResponse]
    public static IStartStream Handle(CreateProjectApi.Command command) =>
        MartenOps.StartStream<Project>(
            command.Id,
            new ProjectCreated
            {
                Id = command.Id,
                Name = command.Name.Trim(),
                Description = command.Description?.Trim() ?? "",
            }
        );
}
