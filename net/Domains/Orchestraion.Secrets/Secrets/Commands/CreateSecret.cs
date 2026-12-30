using Orchestraion.MessageBus;
using Orchestraion.Secrets.Aggregate;
using Orchestraion.Secrets.Crypto;
using Orchestraion.Secrets.Events;
using Orchestraion.Secrets.Projections;
using Orchestraion.Secrets.Services;
using Marten;
using Wolverine.Marten;

namespace Orchestraion.Secrets.Commands;

public static class CreateSecretHandler
{
    public static async Task Validate(
        CreateSecretApi.Command command,
        IQuerySession session,
        IOrchestraionBus bus,
        ISecretsTransportKey transport
    )
    {
        var name = SecretNames.Normalize(command.Name);
        SecretWrites.Open(
            transport,
            command.Value,
            command.Envelope,
            SecretEnvelopeCrypto.CreateAssociatedData(command.Id)
        );

        if (await session.LoadAsync<SecretView.Model>(command.Id) is not null)
        {
            throw new CommandValidationException($"Secret {command.Id} already exists.");
        }

        var existing = await session.LoadAsync<SecretByName.Model>(
            SecretNames.Key(command.ProjectId, name)
        );
        if (existing is { IsActive: true })
        {
            throw new CommandValidationException($"Secret '{name}' already exists in this scope.");
        }

        await ProjectScope.EnsureEditable(command.ProjectId, bus).ConfigureAwait(false);
    }

    [WolverinePost("/create-secret"), EmptyResponse]
    public static IStartStream Handle(
        CreateSecretApi.Command command,
        ISecretProtector protector,
        ISecretsTransportKey transport,
        IDocumentSession session
    )
    {
        var name = command.Name.Trim();
        var value = SecretWrites.Open(
            transport,
            command.Value,
            command.Envelope,
            SecretEnvelopeCrypto.CreateAssociatedData(command.Id)
        );
        var now = DateTimeOffset.UtcNow;
        StoreSecretCiphertextHandler.Handle(
            new StoreSecretCiphertextHandler.Message
            {
                Id = command.Id,
                Payload = protector.Protect(command.Id, value),
            },
            session
        );

        return MartenOps.StartStream<Secret>(
            command.Id,
            new SecretCreated
            {
                Id = command.Id,
                Name = name,
                ProjectId = command.ProjectId,
                CreatedAt = now,
            }
        );
    }
}
