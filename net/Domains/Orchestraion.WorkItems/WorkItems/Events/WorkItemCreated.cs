using System.Text.Json.Nodes;

namespace Orchestraion.WorkItems.Events;

public sealed record WorkItemCreated
{
    public required Guid Id { get; init; }
    public required JsonNode Data { get; init; }
    public required WorkItemStatus Status { get; init; }
    public JsonObject? Metadata { get; init; }
    public required string Actor { get; init; }
    public required string Reason { get; init; }
}
