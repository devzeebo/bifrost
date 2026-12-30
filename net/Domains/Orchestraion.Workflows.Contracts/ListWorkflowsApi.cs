using Orchestraion.MessageBus;

namespace Orchestraion.Workflows.Contracts;

[BusAddress("workflows")]
public static class ListWorkflowsApi
{
    public sealed record Query;

    public sealed record Response
    {
        public sealed record Item
        {
            public required Guid Id { get; init; }
            public required string Name { get; init; }
            public required WorkflowSourceRef Source { get; init; }
            public long? HeadVersion { get; init; }
            public long? PublishedVersion { get; init; }
            public bool HasUnpublishedChanges { get; init; }
        }

        public required IReadOnlyList<Item> Items { get; init; }
    }
}
