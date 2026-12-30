using Orchestraion.MessageBus;

namespace Orchestraion.Skills.Contracts;

[BusAddress("skills")]
public static class ListCapabilitiesApi
{
    public sealed record Query;

    public sealed record Response
    {
        public sealed record Item
        {
            public required Guid Id { get; init; }
            public required string Name { get; init; }
            public bool HasPublishedSkill { get; init; }
        }

        public required IReadOnlyList<Item> Items { get; init; }
    }
}
