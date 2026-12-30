using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orchestraion.DelegateWorkflow.Contracts;

/// <summary>Metadata keys stamped on the work item that runs a delegate workflow.</summary>
public static class DelegateWorkItemDefaults
{
    public const string MetadataDelegateWorkflowIdKey = "delegateWorkflowId";
    public const string MetadataDelegateWorkflowSnapshotKey = "delegateWorkflowSnapshot";
    public const string MetadataDelegateWorkflowVersionKey = "delegateWorkflowVersion";
    public const string MetadataDelegateExecutionStateKey = "delegateExecutionState";
    public const string MetadataWorkspaceKey = "workspace";
    public const string MetadataWorkflowOutputKey = "workflowOutput";

    public static JsonObject AttachmentMetadata(Guid delegateWorkflowId, string? workspace = null)
    {
        var metadata = new JsonObject
        {
            [MetadataDelegateWorkflowIdKey] = delegateWorkflowId.ToString("D"),
        };
        if (!string.IsNullOrWhiteSpace(workspace))
        {
            metadata[MetadataWorkspaceKey] = workspace.Trim();
        }

        return metadata;
    }

    public static bool TryReadDelegateWorkflowId(JsonObject? metadata, out Guid delegateWorkflowId)
    {
        delegateWorkflowId = default;
        return metadata is not null
            && metadata[MetadataDelegateWorkflowIdKey] is JsonValue value
            && value.GetValueKind() == JsonValueKind.String
            && Guid.TryParse(value.GetValue<string>(), out delegateWorkflowId);
    }

    public static bool IsDelegateRoot(JsonObject? metadata) => TryReadDelegateWorkflowId(metadata, out _);

    public static bool TryReadWorkspace(JsonObject? metadata, out string workspace)
    {
        workspace = "";
        if (
            metadata?[MetadataWorkspaceKey] is JsonValue value
            && value.GetValueKind() == JsonValueKind.String
            && value.GetValue<string>().Trim() is { Length: > 0 } trimmed
        )
        {
            workspace = trimmed;
            return true;
        }

        return false;
    }
}
