using System.Text.Json.Nodes;
using Orchestraion.TypeSchema;
using Orchestraion.Workflows.Contracts;
using Json.Schema;

namespace Orchestraion.Workflows.ValueObjects;

/// <summary>Workflow-port wrapper over <see cref="TypeSchemaCompatibility"/>.</summary>
public static class PortSchemaCompatibility
{
    public static void EnsureParseable(string? typescript, WorkflowNode node, WorkflowPort port)
    {
        if (TypeSchemaCompatibility.ParseError(typescript) is { } error)
        {
            throw new CommandValidationException(
                $"Node '{Label(node.Name, node.Id)}' port '{Label(port.Name, port.Id)}' {error}."
            );
        }
    }

    public static JsonSchema ParseWithoutRegistering(JsonNode schema) =>
        TypeSchemaCompatibility.ParseWithoutRegistering(schema);

    public static bool OutputSatisfiesInput(string outputType, string inputType, out string? reason) =>
        TypeSchemaCompatibility.OutputSatisfiesInput(outputType, inputType, out reason);

    public static bool OutputSatisfiesInput(JsonNode output, JsonNode input, out string? reason) =>
        TypeSchemaCompatibility.OutputSatisfiesInput(output, input, out reason);

    static string Label(string? name, Guid id) =>
        string.IsNullOrWhiteSpace(name) ? id.ToString() : name.Trim();
}
