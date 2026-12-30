using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class ListProjectsApi
{
    public sealed record Query
    {
        public bool IncludeArchived { get; init; }
    }

    public sealed record Response
    {
        public sealed record Item
        {
            public required Guid Id { get; init; }
            public required string Name { get; init; }
            public string Description { get; init; } = "";
            public bool IsArchived { get; init; }
            public int RepositoryCount { get; init; }
        }

        public required IReadOnlyList<Item> Items { get; init; }
    }
}
