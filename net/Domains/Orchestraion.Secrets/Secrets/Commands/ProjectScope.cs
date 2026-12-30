using Orchestraion.MessageBus;
using Orchestraion.Projects.Contracts;

namespace Orchestraion.Secrets.Commands;

static class ProjectScope
{
    public static async Task EnsureEditable(Guid? projectId, IOrchestraionBus bus)
    {
        if (projectId is not { } id)
        {
            return;
        }

        GetProjectApi.Response project;
        try
        {
            project = await bus.Request<GetProjectApi.Query, GetProjectApi.Response>(
                    new GetProjectApi.Query { Id = id }
                )
                .ConfigureAwait(false);
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            throw new CommandValidationException($"Project {id} does not exist.");
        }
        catch (Exception ex)
            when (ex is not CommandValidationException and not OperationCanceledException)
        {
            throw new CommandValidationException($"Could not resolve project {id}: {ex.Message}");
        }

        if (project.IsArchived)
        {
            throw new CommandValidationException($"Project {id} is archived.");
        }
    }
}
