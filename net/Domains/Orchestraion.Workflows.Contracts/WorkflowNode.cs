using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Orchestraion.TypeSchema;

namespace Orchestraion.Workflows.Contracts;

public sealed record WorkflowPort
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }

    /// <summary>TypeScript type expression (source of truth).</summary>
    [JsonConverter(typeof(TypeScriptSchemaJsonConverter))]
    public required string Schema { get; init; }
}

public sealed record NodeDefinition
{
    public string? Style { get; init; }
    public JsonNode? Spec { get; init; }
}

public sealed record NodePosition
{
    public required double X { get; init; }
    public required double Y { get; init; }
}

public sealed record WorkflowNode
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required NodePosition Position { get; init; }
    public required IReadOnlyList<WorkflowPort> Inputs { get; init; }
    public required IReadOnlyList<WorkflowPort> Outputs { get; init; }
    public NodeDefinition? Definition { get; init; }
}

public sealed record WorkflowConnection
{
    public required Guid Id { get; init; }
    public required Guid OutputPortId { get; init; }
    public required Guid InputPortId { get; init; }
}
