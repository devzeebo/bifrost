using Orchestraion.MessageBus;

namespace Orchestraion.Orchestrator.Contracts;

[BusAddress("orchestrator")]
public static class ListTerminalTrackedWorkItemsApi
{
    public sealed record Query;

    public sealed record Response
    {
        public required IReadOnlyList<Item> Items { get; init; }
    }

    public sealed record Item
    {
        public required Guid Id { get; init; }
        public required string Status { get; init; }
        public Guid? HolderId { get; init; }
        public DateTimeOffset? CompletedAt { get; init; }
        public string? Title { get; init; }
        public string? Subtitle { get; init; }
        public DateTimeOffset? StatusChangedAt { get; init; }
    }
}
