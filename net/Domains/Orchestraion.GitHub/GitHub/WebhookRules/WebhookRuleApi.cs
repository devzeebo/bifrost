using System.Text.Json.Nodes;

namespace Orchestraion.GitHub.WebhookRules;

public static class CreateWebhookRuleApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required string Event { get; init; }
        public string? Owner { get; init; }
        public string? Repo { get; init; }
        public required string TargetKind { get; init; }
        public required Guid WorkflowId { get; init; }
        public JsonObject? Data { get; init; }
        public required string PayloadField { get; init; }
        public IReadOnlyList<string>? Actions { get; init; }
    }
}

public static class SaveWebhookRuleApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required string Event { get; init; }
        public string? Owner { get; init; }
        public string? Repo { get; init; }
        public required string TargetKind { get; init; }
        public required Guid WorkflowId { get; init; }
        public JsonObject? Data { get; init; }
        public required string PayloadField { get; init; }
        public IReadOnlyList<string>? Actions { get; init; }
    }
}

public static class DeleteWebhookRuleApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}

public static class ListWebhookRulesApi
{
    public sealed record Query;

    public sealed record Response
    {
        public required IReadOnlyList<WebhookRuleResponse> Items { get; init; }
    }
}

public static class GetWebhookRuleApi
{
    public sealed record Query
    {
        public required Guid Id { get; init; }
    }
}

public sealed record WebhookRuleResponse
{
    public required Guid Id { get; init; }
    public required string Event { get; init; }
    public string? Owner { get; init; }
    public string? Repo { get; init; }
    public required string TargetKind { get; init; }
    public required Guid WorkflowId { get; init; }
    public required JsonObject Data { get; init; }
    public required string PayloadField { get; init; }
    public required IReadOnlyList<string> Actions { get; init; }
}
