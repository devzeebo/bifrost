using Orchestraion.Secrets.Crypto;
using Orchestraion.Secrets.Documents;
using Marten;

namespace Orchestraion.Secrets.Services;

public static class StoreSecretCiphertextHandler
{
    public sealed record Message
    {
        public required Guid Id { get; init; }
        public required ProtectedSecret Payload { get; init; }
    }

    public static void Handle(Message message, IDocumentSession session) =>
        session.Store(
            new SecretCiphertext
            {
                Id = message.Id,
                Salt = message.Payload.Salt,
                Nonce = message.Payload.Nonce,
                Ciphertext = message.Payload.Ciphertext,
                Tag = message.Payload.Tag,
            }
        );
}
