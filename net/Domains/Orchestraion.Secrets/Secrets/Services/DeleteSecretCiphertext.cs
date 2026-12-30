using Orchestraion.Secrets.Documents;
using Marten;

namespace Orchestraion.Secrets.Services;

public static class DeleteSecretCiphertextHandler
{
    public sealed record Message
    {
        public required Guid Id { get; init; }
    }

    public static void Handle(Message message, IDocumentSession session) =>
        session.Delete<SecretCiphertext>(message.Id);
}
