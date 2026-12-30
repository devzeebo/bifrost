using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Orchestraion.DelegateWorkflow.Content;

namespace Orchestraion.DelegateWorkflow.Execution;

/// <summary>Delegate graph captured on the root work item when a run starts.</summary>
public sealed record DelegateWorkflowSnapshot
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required long Version { get; init; }
    public string? CommitSha { get; init; }
    public Guid? VersionId { get; init; }
    public required IReadOnlyList<DelegateWorkflowNode> Nodes { get; init; }
    public required IReadOnlyList<DelegateWorkflowConnection> Connections { get; init; }

    public static DelegateWorkflowSnapshot FromResolved(ResolvedDelegateWorkflow resolved) =>
        new()
        {
            Id = resolved.Id,
            Name = resolved.Name,
            Version = resolved.Version,
            CommitSha = resolved.CommitSha,
            VersionId = resolved.VersionId,
            Nodes = resolved.Nodes,
            Connections = resolved.Connections,
        };

    public JsonObject ToJson() => JsonSerializer.SerializeToNode(this, JsonOptions)!.AsObject();

    public static DelegateWorkflowSnapshot? TryRead(JsonObject? metadata) =>
        metadata?[DelegateWorkItemDefaults.MetadataDelegateWorkflowSnapshotKey] is JsonObject node
            ? node.Deserialize<DelegateWorkflowSnapshot>(JsonOptions)
            : null;

    public DelegateWorkflowNode Entry => Nodes.Single(DelegateNodeDefaults.IsWorkItemInput);

    public DelegateWorkflowNode NodeById(Guid id) => Nodes.Single(n => n.Id == id);

    /// <summary>Outgoing transitions from a node, each paired with the target node and input port.</summary>
    public IReadOnlyList<(DelegateWorkflowConnection Connection, DelegateWorkflowNode Target, DelegateWorkflowPort Port)> Outgoing(
        DelegateWorkflowNode node
    )
    {
        var outputs = node.Outputs.Select(p => p.Id).ToHashSet();
        return Connections
            .Where(c => outputs.Contains(c.OutputPortId))
            .Select(c =>
            {
                var target = Nodes.Single(n => n.Inputs.Any(p => p.Id == c.InputPortId));
                return (c, target, target.Inputs.Single(p => p.Id == c.InputPortId));
            })
            .ToList();
    }

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
