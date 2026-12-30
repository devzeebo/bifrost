using Orchestraion.MessageBus;

namespace Orchestraion.Secrets.Contracts;

[BusAddress("secrets")]
public static class CreateSecretApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }

        /// <summary>Plaintext is rejected. The value must arrive sealed to the secrets server key.</summary>
        public string? Value { get; init; }

        public SecretEnvelope? Envelope { get; init; }

        /// <summary>When set, the secret is scoped to this project. Null means global.</summary>
        public Guid? ProjectId { get; init; }
    }
}
