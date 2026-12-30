using Orchestraion.MessageBus;

namespace Orchestraion.Secrets.Contracts;

/// <summary>
/// Bus-only reveal. Not mapped to HTTP. The response is sealed to the caller's public key.
/// </summary>
[BusAddress("secrets")]
public static class RevealSecretApi
{
    public sealed record Query
    {
        public required string Name { get; init; }

        /// <summary>
        /// When set, a project-scoped secret of this name wins; otherwise the global secret is used.
        /// </summary>
        public Guid? ProjectId { get; init; }

        /// <summary>Base64 SPKI public key of the caller that will open the envelope.</summary>
        public required string PublicKey { get; init; }
    }

    public sealed record Response
    {
        public required SecretEnvelope Envelope { get; init; }
    }
}
