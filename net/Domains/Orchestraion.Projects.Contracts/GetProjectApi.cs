using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class GetProjectApi
{
    public sealed record Query
    {
        public required Guid Id { get; init; }
    }

    public sealed record Response
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public string Description { get; init; } = "";
        public bool IsArchived { get; init; }
        public required IReadOnlyList<Guid> RepositoryIds { get; init; }
    }
}
