using Orchestraion.Repositories.Aggregate;
using Orchestraion.Repositories.Events;
using Orchestraion.Repositories.Projections;
using Marten;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Repositories.Commands;

public static class RemoveRepositoryHandler
{
    public static async Task Validate(
        RemoveRepositoryApi.Command command,
        Repository? repository,
        IQuerySession session
    )
    {
        if (repository is null || repository.IsRemoved)
        {
            throw new NotFoundException($"Repository {command.Id} not found.");
        }

        var links = await session.LoadAsync<RepositoryProjects.Model>(command.Id);
        if (links is { ProjectIds.Count: > 0 })
        {
            throw new CommandValidationException(
                $"Repository {command.Id} is still linked to {links.ProjectIds.Count} project(s)."
            );
        }
    }

    [WolverinePost("/remove-repository"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(RemoveRepositoryApi.Command command, Repository repository) =>
        [new RepositoryRemoved { Id = repository.Id, Url = repository.Url }];
}
