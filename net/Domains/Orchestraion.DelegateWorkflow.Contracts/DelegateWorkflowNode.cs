using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Orchestraion.TypeSchema;

namespace Orchestraion.DelegateWorkflow.Contracts;

public static class DelegateNodeStyle
{
    public const string WorkItemInput = "work-item-input";
    public const string ExecuteWorkflow = "execute-workflow";
    public const string Output = "output";
    public const string Gate = "gate";

    public static bool IsKnown(string? style) =>
        style is WorkItemInput or ExecuteWorkflow or Output or Gate;
}

public sealed record DelegateWorkflowPort
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }

    /// <summary>TypeScript type expression (source of truth).</summary>
    [JsonConverter(typeof(TypeScriptSchemaJsonConverter))]
    public required string Schema { get; init; }
}

public sealed record DelegateNodeDefinition
{
    public string? Style { get; init; }
    public JsonNode? Spec { get; init; }
}

public sealed record DelegateNodePosition
{
    public required double X { get; init; }
    public required double Y { get; init; }
}

public sealed record DelegateWorkflowNode
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required DelegateNodePosition Position { get; init; }
    public required IReadOnlyList<DelegateWorkflowPort> Inputs { get; init; }
    public required IReadOnlyList<DelegateWorkflowPort> Outputs { get; init; }
    public DelegateNodeDefinition? Definition { get; init; }
}

public sealed record DelegateWorkflowConnection
{
    public required Guid Id { get; init; }
    public required Guid OutputPortId { get; init; }
    public required Guid InputPortId { get; init; }
}
