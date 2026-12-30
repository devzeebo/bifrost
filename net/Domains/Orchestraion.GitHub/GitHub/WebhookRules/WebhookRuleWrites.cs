using System.Text.Json.Nodes;
using Orchestraion.GitHub.Documents;

namespace Orchestraion.GitHub.WebhookRules;

static class WebhookRuleWrites
{
    public static WebhookRule Normalize(
        Guid id,
        string eventName,
        string? owner,
        string? repo,
        string targetKind,
        Guid workflowId,
        JsonObject? data,
        string payloadField,
        IReadOnlyList<string>? actions
    )
    {
        if (id == Guid.Empty)
        {
            throw new CommandValidationException("Id is required.");
        }

        if (workflowId == Guid.Empty)
        {
            throw new CommandValidationException("Workflow id is required.");
        }

        var normalizedEvent = Required(eventName, "Event").ToLowerInvariant();
        var kind = Required(targetKind, "Target kind").ToLowerInvariant();
        if (kind is not (WebhookRuleMatch.Workflow or WebhookRuleMatch.DelegateWorkflow))
        {
            throw new CommandValidationException("Target kind must be workflow or delegate-workflow.");
        }

        var field = Required(payloadField, "Payload field");
        var staticData = data?.DeepClone() as JsonObject ?? [];
        if (staticData.ContainsKey(field))
        {
            throw new CommandValidationException(
                $"Payload field '{field}' already exists on the static work-item data."
            );
        }

        return new WebhookRule
        {
            Id = id,
            Event = normalizedEvent,
            Owner = Optional(owner),
            Repo = Optional(repo),
            TargetKind = kind,
            WorkflowId = workflowId,
            Data = staticData,
            PayloadField = field,
            Actions = NormalizeActions(actions),
        };
    }

    public static WebhookRuleResponse ToResponse(WebhookRule rule) =>
        new()
        {
            Id = rule.Id,
            Event = rule.Event,
            Owner = rule.Owner,
            Repo = rule.Repo,
            TargetKind = rule.TargetKind,
            WorkflowId = rule.WorkflowId,
            Data = rule.Data.DeepClone() as JsonObject ?? [],
            PayloadField = rule.PayloadField,
            Actions = rule.Actions ?? [],
        };

    static string Required(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new CommandValidationException($"{name} is required.");
        }

        return value.Trim();
    }

    static string? Optional(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim();
    }

    static IReadOnlyList<string> NormalizeActions(IReadOnlyList<string>? actions)
    {
        if (actions is null || actions.Count == 0)
        {
            return [];
        }

        var normalized = new List<string>();
        foreach (var action in actions)
        {
            if (string.IsNullOrWhiteSpace(action))
            {
                continue;
            }

            var value = action.Trim().ToLowerInvariant();
            if (!normalized.Contains(value, StringComparer.Ordinal))
            {
                normalized.Add(value);
            }
        }

        return normalized;
    }
}
