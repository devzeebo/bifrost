using System.Text.Json.Nodes;
using Orchestraion.TypeSchema;

namespace Orchestraion.Workflows.Execution;

public static class WorkflowInputSchema
{
    public static bool Satisfies(JsonNode? instance, string typescriptSchema) =>
        TypeSchemaInstance.Satisfies(instance, typescriptSchema);

    public static bool TryEvaluate(JsonNode? instance, string typescriptSchema, out string? detail) =>
        TypeSchemaInstance.TryEvaluate(instance, typescriptSchema, out detail);
}
