using Bifrost.MessageBus;

namespace Bifrost.Secrets.Contracts;

[BusAddress("secrets")]
public static class DeleteSecretApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
