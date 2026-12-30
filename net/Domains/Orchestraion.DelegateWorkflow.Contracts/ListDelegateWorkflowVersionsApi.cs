using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class ListDelegateWorkflowVersionsApi
{
    public sealed record Query
    {
        public required Guid Id { get; init; }
    }

    public sealed record Response
    {
        public sealed record Item
        {
            public required Guid VersionId { get; init; }
            public required long Version { get; init; }
            public required string CommitSha { get; init; }
            public required string Name { get; init; }
            public required string Message { get; init; }
            public required string Author { get; init; }
            public required DateTimeOffset CommittedAt { get; init; }
            public required bool IsPublished { get; init; }
            public required bool IsHead { get; init; }
        }

        public required Guid Id { get; init; }
        public required DelegateWorkflowSourceRef Source { get; init; }

        /// <summary>Newest first.</summary>
        public required IReadOnlyList<Item> Items { get; init; }
    }
}
