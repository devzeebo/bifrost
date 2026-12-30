namespace Orchestraion.GitHub.Documents;

/// <summary>
/// Integration state: a gate that asked to be woken when this pull request delivers a webhook.
/// This is not workflow run state.
/// </summary>
public sealed class ArmedNodeWake
{
    public required string Id { get; init; }
    public required Guid WorkItemId { get; init; }
    public required Guid NodeId { get; init; }
    public required string Owner { get; init; }
    public required string Repo { get; init; }
    public required int PullNumber { get; init; }

    public static string Identity(Guid workItemId, Guid nodeId) => $"{workItemId:D}:{nodeId:D}";
}
