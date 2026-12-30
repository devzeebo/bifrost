using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orchestraion.DelegateWorkflow.Contracts;

/// <summary>Canonical shapes and spec keys for delegate workflow nodes.</summary>
public static class DelegateNodeDefaults
{
    public const string WorkItemInputName = "Work item";
    public const string WorkItemOutputPortName = "work item";
    public const string OutputName = "Output";
    public const string InputPortBaseName = "in";
    public const string OutputPortName = "out";
    public const string UnknownSchema = "unknown";
    public const string DefaultInputSchema = "unknown";

    public const string InputSchemaKey = "inputSchema";
    public const string WorkflowIdKey = "workflowId";
    public const string DescriptionKey = "description";
    public const string InputTransformersKey = "inputTransformers";
    public const string OutputTransformerKey = "outputTransformer";
    public const string GateBodyKey = "body";
    public const string GatePollIntervalKey = "pollIntervalSeconds";
    public const int DefaultGatePollIntervalSeconds = 1;
    public const int MaxGatePollIntervalSeconds = 3600;
    public const string GateName = "Gate";

    public const string DefaultGateBody = """
        export async function handler({ inputs }) {
          return { ready: true }
        }
        """;

    /// <summary>
    /// The work item a delegate node hands to <c>CreateAttachedWorkItem</c>, wrapping data in the
    /// target workflow's input type.
    /// </summary>
    public static string WorkItemSchema(string dataSchema) =>
        $"{{ data: {dataSchema}; workspace?: string }}";

    public static DelegateWorkflowNode CreateWorkItemInputNode(
        Guid? nodeId = null,
        Guid? outputPortId = null,
        double x = 40,
        double y = 40,
        string? inputSchema = null
    )
    {
        var schema = inputSchema ?? DefaultInputSchema;
        return new DelegateWorkflowNode
        {
            Id = nodeId ?? Guid.NewGuid(),
            Name = WorkItemInputName,
            Position = new DelegateNodePosition { X = x, Y = y },
            Inputs = [],
            Outputs =
            [
                new DelegateWorkflowPort
                {
                    Id = outputPortId ?? Guid.NewGuid(),
                    Name = WorkItemOutputPortName,
                    Schema = WorkItemSchema(schema),
                },
            ],
            Definition = new DelegateNodeDefinition
            {
                Style = DelegateNodeStyle.WorkItemInput,
                Spec = new JsonObject { [InputSchemaKey] = schema },
            },
        };
    }

    public static DelegateWorkflowNode CreateOutputNode(
        Guid? nodeId = null,
        Guid? inputPortId = null,
        double x = 640,
        double y = 40
    ) =>
        new()
        {
            Id = nodeId ?? Guid.NewGuid(),
            Name = OutputName,
            Position = new DelegateNodePosition { X = x, Y = y },
            Inputs =
            [
                new DelegateWorkflowPort
                {
                    Id = inputPortId ?? Guid.NewGuid(),
                    Name = InputPortBaseName,
                    Schema = UnknownSchema,
                },
            ],
            Outputs = [],
            Definition = new DelegateNodeDefinition { Style = DelegateNodeStyle.Output },
        };

    public static DelegateWorkflowNode CreateExecuteWorkflowNode(
        Guid workflowId,
        string name,
        Guid? nodeId = null,
        Guid? inputPortId = null,
        Guid? outputPortId = null,
        double x = 320,
        double y = 40
    ) =>
        new()
        {
            Id = nodeId ?? Guid.NewGuid(),
            Name = name,
            Position = new DelegateNodePosition { X = x, Y = y },
            Inputs =
            [
                new DelegateWorkflowPort
                {
                    Id = inputPortId ?? Guid.NewGuid(),
                    Name = InputPortBaseName,
                    Schema = UnknownSchema,
                },
            ],
            Outputs =
            [
                new DelegateWorkflowPort
                {
                    Id = outputPortId ?? Guid.NewGuid(),
                    Name = OutputPortName,
                    Schema = UnknownSchema,
                },
            ],
            Definition = new DelegateNodeDefinition
            {
                Style = DelegateNodeStyle.ExecuteWorkflow,
                Spec = new JsonObject { [WorkflowIdKey] = workflowId.ToString("D") },
            },
        };

    public static DelegateWorkflowNode CreateGateNode(
        string body = DefaultGateBody,
        Guid? nodeId = null,
        Guid? inputPortId = null,
        Guid? outputPortId = null,
        double x = 320,
        double y = 40
    ) =>
        new()
        {
            Id = nodeId ?? Guid.NewGuid(),
            Name = GateName,
            Position = new DelegateNodePosition { X = x, Y = y },
            Inputs =
            [
                new DelegateWorkflowPort
                {
                    Id = inputPortId ?? Guid.NewGuid(),
                    Name = InputPortBaseName,
                    Schema = UnknownSchema,
                },
            ],
            Outputs =
            [
                new DelegateWorkflowPort
                {
                    Id = outputPortId ?? Guid.NewGuid(),
                    Name = OutputPortName,
                    Schema = UnknownSchema,
                },
            ],
            Definition = new DelegateNodeDefinition
            {
                Style = DelegateNodeStyle.Gate,
                Spec = new JsonObject { [GateBodyKey] = body },
            },
        };

    public static bool IsWorkItemInput(DelegateWorkflowNode node) =>
        node.Definition?.Style == DelegateNodeStyle.WorkItemInput;

    public static bool IsExecuteWorkflow(DelegateWorkflowNode node) =>
        node.Definition?.Style == DelegateNodeStyle.ExecuteWorkflow;

    public static bool IsOutput(DelegateWorkflowNode node) =>
        node.Definition?.Style == DelegateNodeStyle.Output;

    public static bool IsGate(DelegateWorkflowNode node) =>
        node.Definition?.Style == DelegateNodeStyle.Gate;

    public static string? ReadGateBody(DelegateWorkflowNode node) => ReadString(node, GateBodyKey);

    /// <summary>Seconds between gate script runs while it is not ready; defaults to one second.</summary>
    public static TimeSpan ReadGatePollInterval(DelegateWorkflowNode node) =>
        TimeSpan.FromSeconds(
            node.Definition?.Spec is JsonObject spec
            && spec[GatePollIntervalKey] is JsonValue value
            && value.GetValueKind() == JsonValueKind.Number
            && int.TryParse(value.ToJsonString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            && seconds is >= 1 and <= MaxGatePollIntervalSeconds
                ? seconds
                : DefaultGatePollIntervalSeconds
        );

    /// <summary>
    /// Key that names a node as a routing candidate: <c>output</c>, a gate's node id, or an
    /// execute-workflow node's workflow id.
    /// </summary>
    public static string CandidateKey(DelegateWorkflowNode node) =>
        IsOutput(node) ? DelegateNodeStyle.Output
        : IsGate(node) ? node.Id.ToString("D")
        : ReadWorkflowId(node)?.ToString("D") ?? node.Id.ToString("D");

    public static Guid? ReadWorkflowId(DelegateWorkflowNode node) =>
        ReadString(node, WorkflowIdKey) is { } raw && Guid.TryParse(raw, out var id) ? id : null;

    public static string? ReadDescription(DelegateWorkflowNode node) => ReadString(node, DescriptionKey);

    public static string? ReadOutputTransformer(DelegateWorkflowNode node) =>
        ReadString(node, OutputTransformerKey);

    public static string? ReadInputTransformer(DelegateWorkflowNode node, Guid portId)
    {
        if (
            node.Definition?.Spec is JsonObject spec
            && spec[InputTransformersKey] is JsonObject transformers
            && transformers[portId.ToString("D")] is JsonValue value
            && value.GetValueKind() == JsonValueKind.String
        )
        {
            var body = value.GetValue<string>();
            return string.IsNullOrWhiteSpace(body) ? null : body;
        }

        return null;
    }

    public static string? ReadInputSchema(DelegateWorkflowNode node) => ReadString(node, InputSchemaKey);

    static string? ReadString(DelegateWorkflowNode node, string key)
    {
        if (
            node.Definition?.Spec is JsonObject spec
            && spec[key] is JsonValue value
            && value.GetValueKind() == JsonValueKind.String
        )
        {
            var text = value.GetValue<string>();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        return null;
    }
}
