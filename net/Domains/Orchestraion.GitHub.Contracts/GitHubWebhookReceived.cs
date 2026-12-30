using System.Text.Json.Nodes;

namespace Orchestraion.GitHub.Contracts;

/// <summary>
/// A verified GitHub webhook delivery. Consumers that want the GitHub event
/// itself listen for this; engines wake only from <c>WakeNode</c>.
/// </summary>
public sealed record GitHubWebhookReceived
{
    public required string Event { get; init; }
    public required string DeliveryId { get; init; }
    public required string Owner { get; init; }
    public required string Repo { get; init; }
    public required int PullNumber { get; init; }
    public required JsonObject Payload { get; init; }
}
