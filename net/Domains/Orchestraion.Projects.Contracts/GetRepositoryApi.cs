using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class GetRepositoryApi
{
    public sealed record Query
    {
        public required Guid Id { get; init; }
    }

    public sealed record Response
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public required string Url { get; init; }
        public required string DefaultBranch { get; init; }
        public required IReadOnlyList<Guid> ProjectIds { get; init; }
    }
}
