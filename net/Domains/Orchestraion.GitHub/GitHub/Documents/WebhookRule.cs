using System.Text.Json.Nodes;

namespace Orchestraion.GitHub.Documents;

/// <summary>
/// A verified GitHub delivery that matches this rule starts an attached workflow or
/// delegate-workflow run. This is integration configuration, not workflow run state.
/// </summary>
public sealed class WebhookRule
{
    public required Guid Id { get; init; }
    public required string Event { get; init; }
    public string? Owner { get; init; }
    public string? Repo { get; init; }
    public required string TargetKind { get; init; }
    public required Guid WorkflowId { get; init; }
    public required JsonObject Data { get; init; }
    public required string PayloadField { get; init; }
    public IReadOnlyList<string> Actions { get; init; } = [];
}
