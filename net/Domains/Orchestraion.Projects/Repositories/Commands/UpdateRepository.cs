using Orchestraion.Repositories.Aggregate;
using Orchestraion.Repositories.Events;
using Orchestraion.Repositories.ValueObjects;
using Marten;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Repositories.Commands;

public static class UpdateRepositoryHandler
{
    public static async Task Validate(
        UpdateRepositoryApi.Command command,
        Repository? repository,
        IQuerySession session
    )
    {
        if (repository is null || repository.IsRemoved)
        {
            throw new NotFoundException($"Repository {command.Id} not found.");
        }

        var details = RepositoryDetails.From(command.Name, command.Url, command.DefaultBranch);
        await RepositoryUrls.EnsureAvailable(session, details.Url, command.Id);
    }

    [WolverinePost("/update-repository"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(UpdateRepositoryApi.Command command, Repository repository)
    {
        var details = RepositoryDetails.From(command.Name, command.Url, command.DefaultBranch);
        if (
            details.Name == repository.Name
            && details.Url == repository.Url
            && details.DefaultBranch == repository.DefaultBranch
        )
        {
            return [];
        }

        return
        [
            new RepositoryUpdated
            {
                Id = repository.Id,
                Name = details.Name,
                Url = details.Url,
                PreviousUrl = repository.Url,
                DefaultBranch = details.DefaultBranch,
            },
        ];
    }
}
