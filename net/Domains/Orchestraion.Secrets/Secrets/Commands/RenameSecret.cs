using Orchestraion.MessageBus;
using Orchestraion.Secrets.Aggregate;
using Orchestraion.Secrets.Events;
using Orchestraion.Secrets.Projections;
using Marten;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Secrets.Commands;

public static class RenameSecretHandler
{
    public static async Task Validate(
        RenameSecretApi.Command command,
        Secret? secret,
        IQuerySession session,
        IOrchestraionBus bus
    )
    {
        var existing = SecretGuards.Exists(secret, command.Id);
        var name = SecretNames.Normalize(command.Name);
        await ProjectScope.EnsureEditable(existing.ProjectId, bus).ConfigureAwait(false);

        if (name == existing.Name)
        {
            return;
        }

        var taken = await session.LoadAsync<SecretByName.Model>(
            SecretNames.Key(existing.ProjectId, name)
        );
        if (taken is { IsActive: true })
        {
            throw new CommandValidationException($"Secret '{name}' already exists in this scope.");
        }
    }

    [WolverinePost("/rename-secret"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(RenameSecretApi.Command command, Secret secret)
    {
        var name = command.Name.Trim();
        return name == secret.Name
            ? []
            :
            [
                new SecretRenamed
                {
                    Name = name,
                    PreviousName = secret.Name,
                    ProjectId = secret.ProjectId,
                    UpdatedAt = DateTimeOffset.UtcNow,
                },
            ];
    }
}
