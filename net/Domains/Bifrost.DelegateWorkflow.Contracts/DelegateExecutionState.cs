using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bifrost.DelegateWorkflow.Contracts;

/// <summary>
/// Run state of a delegate workflow, stored on the delegate root work item at
/// <c>metadata.delegateExecutionState</c>. The delegate workflow domain itself keeps no run state.
/// </summary>
public sealed record DelegateExecutionState
{
    public sealed record Decision
    {
        /// <summary>Chosen workflow id, or <c>output</c>.</summary>
        public required string Workflow { get; init; }
        public required string Reasoning { get; init; }
    }

    public sealed record Step
    {
        public required int Index { get; init; }
        public required Guid NodeId { get; init; }
        public string? NodeName { get; init; }
        public Guid? WorkflowId { get; init; }
        public Guid? TriggeringPortId { get; init; }
        public Guid? SubWorkItemId { get; init; }
        public JsonNode? Input { get; init; }
        public JsonNode? Output { get; init; }
        public Decision? Decision { get; init; }
    }

    /// <summary>Node whose value is <see cref="CurrentValue"/> (the last completed node).</summary>
    public required Guid CurrentNodeId { get; init; }
    public JsonNode? CurrentValue { get; init; }

    /// <summary>Node, port, and input of the sub-workflow run in flight; null between steps.</summary>
    public Guid? ActiveNodeId { get; init; }
    public Guid? TriggeringPortId { get; init; }
    public Guid? ActiveSubWorkItemId { get; init; }
    public JsonNode? ActiveInput { get; init; }

    /// <summary>Work item <c>{ data, workspace? }</c> handed to the sub-workflow.</summary>
    public JsonNode? ActiveWorkItem { get; init; }
    public Decision? ActiveDecision { get; init; }

    public IReadOnlyList<Step> Steps { get; init; } = [];

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static DelegateExecutionState? TryRead(JsonObject? metadata)
    {
        if (metadata?[DelegateWorkItemDefaults.MetadataDelegateExecutionStateKey] is not JsonObject raw)
        {
            return null;
        }

        try
        {
            return raw.Deserialize<DelegateExecutionState>(JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public JsonNode ToJson() => JsonSerializer.SerializeToNode(this, JsonOptions)!;
}
