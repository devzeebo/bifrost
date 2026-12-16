using Bifrost.MessageBus;

namespace Bifrost.Secrets.Contracts;

[BusAddress("secrets")]
public static class RenameSecretApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
    }
}
