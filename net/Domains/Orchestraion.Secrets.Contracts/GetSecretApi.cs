using Orchestraion.MessageBus;

namespace Orchestraion.Secrets.Contracts;

[BusAddress("secrets")]
public static class GetSecretApi
{
    public sealed record Query
    {
        public required Guid Id { get; init; }
    }

    public sealed record Response
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public Guid? ProjectId { get; init; }
        public required DateTimeOffset CreatedAt { get; init; }
        public required DateTimeOffset UpdatedAt { get; init; }
    }
}
