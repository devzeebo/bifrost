using Orchestraion.MessageBus;

namespace Orchestraion.Secrets.Contracts;

[BusAddress("secrets")]
public static class GetSecretsPublicKeyApi
{
    public sealed record Query;

    public sealed record Response
    {
        public required string KeyId { get; init; }
        public required string Algorithm { get; init; }
        public required string PublicKey { get; init; }
    }
}
