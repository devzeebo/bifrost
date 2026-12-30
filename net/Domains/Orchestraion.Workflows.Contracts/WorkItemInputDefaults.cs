using System.Text.Json.Nodes;

namespace Orchestraion.Workflows.Contracts;

/// <summary>
/// Canonical shape for the non-deletable work-item-input node and the metadata key
/// stamped when a work item is attached to a workflow.
/// </summary>
public static class WorkItemInputDefaults
{
    public const string MetadataWorkflowIdKey = "workflowId";
    public const string MetadataWorkflowSnapshotKey = "workflowSnapshot";
    public const string MetadataWorkflowVersionKey = "workflowVersion";
    public const string MetadataWorkflowRunIdKey = "workflowRunId";
    public const string MetadataWorkspaceKey = "workspace";
    public const string MetadataRootWorkItemIdKey = "rootWorkItemId";
    public const string MetadataNodeIdKey = "nodeId";
    public const string MetadataNodeNameKey = "nodeName";
    public const string MetadataIssuedInputsKey = "issuedInputs";
    public const string MetadataProducedOutputsKey = "producedOutputs";
    public const string MetadataParentWorkItemIdKey = "parentWorkItemId";
    public const string DefaultNodeName = "Work item";
    public const string OutputPortName = "work item";

    /// <summary>Fixed TypeScript type on the work-item-input output port.</summary>
    public const string OutputSchema = "object";

    /// <summary>Default Input Schema stored on definition.spec (not a port).</summary>
    public const string DefaultInputSchema = "unknown";

    public static WorkflowNode CreateNode(
        Guid? nodeId = null,
        Guid? outputPortId = null,
        double x = 40,
        double y = 40,
        string? inputSchema = null
    )
    {
        var schema = inputSchema ?? DefaultInputSchema;
        return new WorkflowNode
        {
            Id = nodeId ?? Guid.NewGuid(),
            Name = DefaultNodeName,
            Position = new NodePosition { X = x, Y = y },
            Inputs = [],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = outputPortId ?? Guid.NewGuid(),
                    Name = OutputPortName,
                    Schema = OutputSchema,
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.WorkItemInput,
                Spec = new JsonObject { ["inputSchema"] = schema },
            },
        };
    }

    public static bool IsWorkItemInput(WorkflowNode node) =>
        string.Equals(
            node.Definition?.Style,
            DefinitionStyle.WorkItemInput,
            StringComparison.Ordinal
        );

    public static JsonObject AttachmentMetadata(
        Guid workflowId,
        string? workspace = null,
        Guid? parentWorkItemId = null
    )
    {
        var metadata = new JsonObject { [MetadataWorkflowIdKey] = workflowId.ToString() };
        if (!string.IsNullOrWhiteSpace(workspace))
        {
            metadata[MetadataWorkspaceKey] = workspace.Trim();
        }

        if (parentWorkItemId is { } parentId)
        {
            metadata[MetadataParentWorkItemIdKey] = parentId.ToString();
        }

        return metadata;
    }

    public static bool TryReadParentWorkItemId(JsonObject? metadata, out Guid parentWorkItemId)
    {
        parentWorkItemId = default;
        if (
            metadata is null
            || !metadata.TryGetPropertyValue(MetadataParentWorkItemIdKey, out var node)
            || node is null
        )
        {
            return false;
        }

        if (node.GetValueKind() == System.Text.Json.JsonValueKind.String)
        {
            return Guid.TryParse(node.GetValue<string>(), out parentWorkItemId);
        }

        return false;
    }

    public static bool TryReadWorkspace(JsonObject? metadata, out string workspace)
    {
        workspace = "";
        if (
            metadata is null
            || !metadata.TryGetPropertyValue(MetadataWorkspaceKey, out var node)
            || node is null
        )
        {
            return false;
        }

        if (node.GetValueKind() == System.Text.Json.JsonValueKind.String)
        {
            var raw = node.GetValue<string>().Trim();
            if (raw.Length == 0)
            {
                return false;
            }

            workspace = raw;
            return true;
        }

        return false;
    }

    public static bool TryReadAttachedWorkflowId(JsonObject? metadata, out Guid workflowId)
    {
        workflowId = default;
        if (
            metadata is null
            || !metadata.TryGetPropertyValue(MetadataWorkflowIdKey, out var node)
            || node is null
        )
        {
            return false;
        }

        if (node.GetValueKind() == System.Text.Json.JsonValueKind.String)
        {
            return Guid.TryParse(node.GetValue<string>(), out workflowId);
        }

        return false;
    }

    public static bool TryReadRootWorkItemId(JsonObject? metadata, out Guid rootWorkItemId)
    {
        rootWorkItemId = default;
        if (
            metadata is null
            || !metadata.TryGetPropertyValue(MetadataRootWorkItemIdKey, out var node)
            || node is null
        )
        {
            return false;
        }

        if (node.GetValueKind() == System.Text.Json.JsonValueKind.String)
        {
            return Guid.TryParse(node.GetValue<string>(), out rootWorkItemId);
        }

        return false;
    }

    public static bool TryReadWorkflowRunId(JsonObject? metadata, out Guid workflowRunId)
    {
        workflowRunId = default;
        if (
            metadata is null
            || !metadata.TryGetPropertyValue(MetadataWorkflowRunIdKey, out var node)
            || node is null
        )
        {
            return false;
        }

        if (node.GetValueKind() == System.Text.Json.JsonValueKind.String)
        {
            return Guid.TryParse(node.GetValue<string>(), out workflowRunId);
        }

        return false;
    }

    public static bool IsAttachedWorkflowRoot(JsonObject? metadata) =>
        TryReadAttachedWorkflowId(metadata, out _) && !TryReadRootWorkItemId(metadata, out _);
}
