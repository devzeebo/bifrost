using Orchestraion.MessageBus;

namespace Orchestraion.Secrets.Contracts;

[BusAddress("secrets")]
public static class ListSecretsApi
{
    public sealed record Query
    {
        /// <summary>When omitted, lists global secrets. When set, lists that project's secrets.</summary>
        public Guid? ProjectId { get; init; }
    }

    public sealed record Response
    {
        public sealed record Item
        {
            public required Guid Id { get; init; }
            public required string Name { get; init; }
            public Guid? ProjectId { get; init; }
            public required DateTimeOffset CreatedAt { get; init; }
            public required DateTimeOffset UpdatedAt { get; init; }
        }

        public required IReadOnlyList<Item> Items { get; init; }
    }
}
