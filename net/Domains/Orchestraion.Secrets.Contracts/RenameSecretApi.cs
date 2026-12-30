using Orchestraion.MessageBus;

namespace Orchestraion.Secrets.Contracts;

[BusAddress("secrets")]
public static class RenameSecretApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
    }
}
