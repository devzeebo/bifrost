using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Orchestraion.DelegateWorkflow.Contracts;
using Orchestraion.GitHub.Documents;
using Orchestraion.MessageBus;
using Orchestraion.Rpc;
using Orchestraion.Workflows.Contracts;

namespace Orchestraion.GitHub.WebhookRules;

static class WebhookRuleMatch
{
    public const string Workflow = "workflow";
    public const string DelegateWorkflow = "delegate-workflow";
    public const string Actor = "github";

    public static bool Matches(WebhookRule rule, string eventName, string owner, string repo, string action)
    {
        if (!string.Equals(rule.Event, eventName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (rule.Owner is { Length: > 0 } && !EqualsFilter(rule.Owner, owner))
        {
            return false;
        }

        if (rule.Repo is { Length: > 0 } && !EqualsFilter(rule.Repo, repo))
        {
            return false;
        }

        if (rule.Actions is { Count: > 0 })
        {
            if (action.Length == 0)
            {
                return false;
            }

            var matched = false;
            foreach (var allowed in rule.Actions)
            {
                if (string.Equals(allowed, action, StringComparison.OrdinalIgnoreCase))
                {
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                return false;
            }
        }

        return true;
    }

    public static Guid WorkItemId(string deliveryId, Guid ruleId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{deliveryId}:{ruleId:D}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    public static JsonObject Data(WebhookRule rule, JsonObject payload)
    {
        var data = rule.Data.DeepClone() as JsonObject ?? [];
        data[rule.PayloadField] = payload.DeepClone();
        return data;
    }

    public static async Task Start(
        WebhookRule rule,
        string eventName,
        string deliveryId,
        JsonObject payload,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        var workItemId = WorkItemId(deliveryId, rule.Id);
        var data = Data(rule, payload);
        var reason = $"GitHub {eventName} delivery {deliveryId}";
        if (string.Equals(rule.TargetKind, DelegateWorkflow, StringComparison.OrdinalIgnoreCase))
        {
            await bus.Request<CreateAttachedDelegateWorkItemApi.Command, Unit>(
                new CreateAttachedDelegateWorkItemApi.Command
                {
                    WorkItemId = workItemId,
                    DelegateWorkflowId = rule.WorkflowId,
                    Data = data,
                    Status = "pending",
                    Actor = Actor,
                    Reason = reason,
                },
                cancellationToken
            );
            return;
        }

        await bus.Request<CreateAttachedWorkItemApi.Command, Unit>(
            new CreateAttachedWorkItemApi.Command
            {
                WorkItemId = workItemId,
                WorkflowId = rule.WorkflowId,
                Data = data,
                Status = "pending",
                Actor = Actor,
                Reason = reason,
            },
            cancellationToken
        );
    }

    static bool EqualsFilter(string filter, string value) =>
        value.Length > 0 && string.Equals(filter, value, StringComparison.OrdinalIgnoreCase);
}
