using System.Text.Json.Nodes;
using Orchestraion.MessageBus;

namespace Orchestraion.WorkItems.Contracts;

[BusAddress("work-items")]
public static class CreateWorkItemApi
{
    public sealed record Command : WorkItemCommand
    {
        public required Guid Id { get; init; }
        public required JsonNode Data { get; init; }
        public required WorkItemStatus Status { get; init; }
        public JsonObject? Metadata { get; init; }
    }
}
