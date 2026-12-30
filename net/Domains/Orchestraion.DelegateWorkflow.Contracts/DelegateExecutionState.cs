using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orchestraion.DelegateWorkflow.Contracts;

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

        /// <summary>True when a gate chose the target instead of the router.</summary>
        public bool Forced { get; init; }
    }

    /// <summary>Gate-chosen routing for the next transition, resolved to outgoing target node ids.</summary>
    public sealed record PendingRoute
    {
        public Guid? ForcedNodeId { get; init; }

        /// <summary>Targets the router may pick from; ignored when <see cref="ForcedNodeId"/> is set.</summary>
        public IReadOnlyList<Guid>? AllowedNodeIds { get; init; }
    }

    public static class Kinds
    {
        public const string Workflow = "workflow";
        public const string Gate = "gate";
    }

    public sealed record Step
    {
        public required int Index { get; init; }
        public required Guid NodeId { get; init; }
        public string? NodeName { get; init; }

        /// <summary><see cref="Kinds.Workflow"/>, <see cref="Kinds.Gate"/>, or null for the output step.</summary>
        public string? Kind { get; init; }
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

    /// <summary>Node, port, and input of the sub-workflow run or gate in flight; null between steps.</summary>
    public Guid? ActiveNodeId { get; init; }

    /// <summary>Kind of the active node (<see cref="Kinds"/>); a gate has no sub work item.</summary>
    public string? ActiveKind { get; init; }
    public Guid? TriggeringPortId { get; init; }
    public Guid? ActiveSubWorkItemId { get; init; }
    public JsonNode? ActiveInput { get; init; }

    /// <summary>Work item <c>{ data, workspace? }</c> handed to the sub-workflow.</summary>
    public JsonNode? ActiveWorkItem { get; init; }
    public Decision? ActiveDecision { get; init; }

    /// <summary>Routing a just-opened gate asked for; consumed by the next transition.</summary>
    public PendingRoute? NextRoute { get; init; }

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
