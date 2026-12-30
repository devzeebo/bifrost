using Orchestraion.Repositories.Aggregate;
using Orchestraion.Repositories.Events;
using Orchestraion.Repositories.Projections;
using Orchestraion.Repositories.ValueObjects;
using Marten;
using Wolverine.Marten;

namespace Orchestraion.Repositories.Commands;

public static class RegisterRepositoryHandler
{
    public static async Task Validate(RegisterRepositoryApi.Command command, IQuerySession session)
    {
        var details = RepositoryDetails.From(command.Name, command.Url, command.DefaultBranch);

        if (await session.LoadAsync<RepositoryView.Model>(command.Id) is not null)
        {
            throw new CommandValidationException($"Repository {command.Id} already exists.");
        }

        await RepositoryUrls.EnsureAvailable(session, details.Url, command.Id);
    }

    [WolverinePost("/register-repository"), EmptyResponse]
    public static IStartStream Handle(RegisterRepositoryApi.Command command)
    {
        var details = RepositoryDetails.From(command.Name, command.Url, command.DefaultBranch);
        return MartenOps.StartStream<Repository>(
            command.Id,
            new RepositoryRegistered
            {
                Id = command.Id,
                Name = details.Name,
                Url = details.Url,
                DefaultBranch = details.DefaultBranch,
            }
        );
    }
}
