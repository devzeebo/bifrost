using System.Text.Json.Nodes;

namespace Orchestraion.Workflows.Contracts;

/// <summary>
/// Shared names and helpers for inline (non-worker) gate and retry nodes.
/// </summary>
public static class InlineNodeDefaults
{
    public const string MetadataGenerationKey = "generation";
    public const string MetadataInlineStateKey = "inlineState";

    public const string RetryInputPortName = "input";
    public const string RetryRetryPortName = "retry";
    public const string RetryOutputPortName = "out";
    public const string MaxRetriesKey = "maxRetries";

    public static bool IsRetry(WorkflowNode node) =>
        string.Equals(node.Definition?.Style, DefinitionStyle.Retry, StringComparison.Ordinal);

    public static bool IsGate(WorkflowNode node) =>
        string.Equals(node.Definition?.Style, DefinitionStyle.Gate, StringComparison.Ordinal);

    public static bool IsInline(WorkflowNode node) => IsRetry(node) || IsGate(node);

    public static bool IsWorkerScheduled(WorkflowNode node) =>
        !WorkItemInputDefaults.IsWorkItemInput(node)
        && !WorkflowOutputDefaults.IsWorkflowOutput(node)
        && !IsInline(node);

    public static int ReadMaxRetries(WorkflowNode node)
    {
        if (
            node.Definition?.Spec is JsonObject spec
            && spec.TryGetPropertyValue(MaxRetriesKey, out var raw)
            && raw is not null
            && raw.GetValueKind() == System.Text.Json.JsonValueKind.Number
        )
        {
            try
            {
                return raw.GetValue<int>();
            }
            catch (InvalidOperationException)
            {
                return checked((int)raw.GetValue<long>());
            }
        }

        throw new InvalidOperationException(
            $"Retry node '{node.Name}' is missing a numeric '{MaxRetriesKey}'."
        );
    }

    public static string? ReadGateBody(WorkflowNode node)
    {
        if (
            node.Definition?.Spec is JsonObject spec
            && spec.TryGetPropertyValue("body", out var body)
            && body is not null
            && body.GetValueKind() == System.Text.Json.JsonValueKind.String
        )
        {
            return body.GetValue<string>();
        }

        return null;
    }
}
