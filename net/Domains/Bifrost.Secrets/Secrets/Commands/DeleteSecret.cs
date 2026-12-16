using Bifrost.Secrets.Aggregate;
using Bifrost.Secrets.Events;
using Bifrost.Secrets.Services;
using Marten;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Bifrost.Secrets.Commands;

public static class DeleteSecretHandler
{
    public static void Validate(DeleteSecretApi.Command command, Secret? secret) =>
        SecretGuards.Exists(secret, command.Id);

    [WolverinePost("/delete-secret"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(
        DeleteSecretApi.Command command,
        Secret secret,
        IDocumentSession session
    )
    {
        DeleteSecretCiphertextHandler.Handle(
            new DeleteSecretCiphertextHandler.Message { Id = secret.Id },
            session
        );

        return [new SecretDeleted { Name = secret.Name, ProjectId = secret.ProjectId }];
    }
}
