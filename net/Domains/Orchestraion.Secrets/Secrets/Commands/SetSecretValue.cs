using Orchestraion.MessageBus;
using Orchestraion.Secrets.Aggregate;
using Orchestraion.Secrets.Crypto;
using Orchestraion.Secrets.Events;
using Orchestraion.Secrets.Services;
using Marten;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Secrets.Commands;

public static class SetSecretValueHandler
{
    public static async Task Validate(
        SetSecretValueApi.Command command,
        Secret? secret,
        IOrchestraionBus bus,
        ISecretsTransportKey transport
    )
    {
        var existing = SecretGuards.Exists(secret, command.Id);
        SecretWrites.Open(
            transport,
            command.Value,
            command.Envelope,
            SecretEnvelopeCrypto.SetAssociatedData(command.Id)
        );
        await ProjectScope.EnsureEditable(existing.ProjectId, bus).ConfigureAwait(false);
    }

    [WolverinePost("/set-secret-value"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(
        SetSecretValueApi.Command command,
        Secret secret,
        ISecretProtector protector,
        ISecretsTransportKey transport,
        IDocumentSession session
    )
    {
        var value = SecretWrites.Open(
            transport,
            command.Value,
            command.Envelope,
            SecretEnvelopeCrypto.SetAssociatedData(secret.Id)
        );
        StoreSecretCiphertextHandler.Handle(
            new StoreSecretCiphertextHandler.Message
            {
                Id = secret.Id,
                Payload = protector.Protect(secret.Id, value),
            },
            session
        );

        return [new SecretValueChanged { UpdatedAt = DateTimeOffset.UtcNow }];
    }
}
