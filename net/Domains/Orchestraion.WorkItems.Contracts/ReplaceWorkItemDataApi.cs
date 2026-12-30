using System.Text.Json.Nodes;
using Orchestraion.MessageBus;

namespace Orchestraion.WorkItems.Contracts;

[BusAddress("work-items")]
public static class ReplaceWorkItemDataApi
{
    public sealed record Command : WorkItemCommand
    {
        public required Guid Id { get; init; }
        public required JsonNode Data { get; init; }
    }
}
