using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class ListDelegateWorkflowsApi
{
    public sealed record Query;

    public sealed record Response
    {
        public sealed record Item
        {
            public required Guid Id { get; init; }
            public required string Name { get; init; }
            public required DelegateWorkflowSourceRef Source { get; init; }
            public long? HeadVersion { get; init; }
            public long? PublishedVersion { get; init; }
            public bool HasUnpublishedChanges { get; init; }
        }

        public required IReadOnlyList<Item> Items { get; init; }
    }
}
