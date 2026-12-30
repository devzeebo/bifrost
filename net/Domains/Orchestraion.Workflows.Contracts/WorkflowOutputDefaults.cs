using System.Text.Json.Nodes;

namespace Orchestraion.Workflows.Contracts;

/// <summary>
/// Canonical shape for the static output node. Its single input port inherits the
/// schema of whatever output port feeds it; the delivered value is recorded on the
/// run's root work item metadata.
/// </summary>
public static class WorkflowOutputDefaults
{
    public const string DefaultNodeName = "Output";
    public const string InputPortName = "output";
    public const string DefaultSchema = "unknown";
    public const string MetadataWorkflowOutputKey = "workflowOutput";
    public const string ValueKey = "value";

    public static WorkflowNode CreateNode(
        Guid? nodeId = null,
        Guid? inputPortId = null,
        double x = 640,
        double y = 40
    ) =>
        new()
        {
            Id = nodeId ?? Guid.NewGuid(),
            Name = DefaultNodeName,
            Position = new NodePosition { X = x, Y = y },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = inputPortId ?? Guid.NewGuid(),
                    Name = InputPortName,
                    Schema = DefaultSchema,
                },
            ],
            Outputs = [],
            Definition = new NodeDefinition { Style = DefinitionStyle.Output, Spec = null },
        };

    public static bool IsWorkflowOutput(WorkflowNode node) =>
        string.Equals(node.Definition?.Style, DefinitionStyle.Output, StringComparison.Ordinal);

    public static JsonObject Envelope(JsonNode? value) =>
        new() { [ValueKey] = value?.DeepClone() };

    public static bool TryReadWorkflowOutput(JsonObject? metadata, out JsonNode? value)
    {
        value = null;
        if (
            metadata is null
            || !metadata.TryGetPropertyValue(MetadataWorkflowOutputKey, out var node)
            || node is not JsonObject envelope
            || !envelope.ContainsKey(ValueKey)
        )
        {
            return false;
        }

        value = envelope[ValueKey]?.DeepClone();
        return true;
    }
}
