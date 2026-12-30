using Orchestraion.MessageBus;

namespace Orchestraion.Secrets.Contracts;

[BusAddress("secrets")]
public static class SetSecretValueApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }

        /// <summary>Plaintext is rejected. The value must arrive sealed to the secrets server key.</summary>
        public string? Value { get; init; }

        public SecretEnvelope? Envelope { get; init; }
    }
}
