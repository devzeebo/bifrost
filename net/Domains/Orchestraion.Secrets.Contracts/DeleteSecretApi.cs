using Orchestraion.MessageBus;

namespace Orchestraion.Secrets.Contracts;

[BusAddress("secrets")]
public static class DeleteSecretApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
