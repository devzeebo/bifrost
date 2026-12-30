using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class ListRepositoriesApi
{
    public sealed record Query;

    public sealed record Response
    {
        public sealed record Item
        {
            public required Guid Id { get; init; }
            public required string Name { get; init; }
            public required string Url { get; init; }
            public required string DefaultBranch { get; init; }
        }

        public required IReadOnlyList<Item> Items { get; init; }
    }
}
