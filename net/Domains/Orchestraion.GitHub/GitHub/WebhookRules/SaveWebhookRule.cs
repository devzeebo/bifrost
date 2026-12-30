using Orchestraion.GitHub.Documents;
using Marten;
using Wolverine.Http;

namespace Orchestraion.GitHub.WebhookRules;

public static class SaveWebhookRuleHandler
{
    public static async Task Validate(SaveWebhookRuleApi.Command command, IQuerySession session)
    {
        WebhookRuleWrites.Normalize(
            command.Id,
            command.Event,
            command.Owner,
            command.Repo,
            command.TargetKind,
            command.WorkflowId,
            command.Data,
            command.PayloadField,
            command.Actions
        );

        if (await session.LoadAsync<WebhookRule>(command.Id) is null)
        {
            throw new NotFoundException($"Webhook rule {command.Id} not found.");
        }
    }

    [WolverinePost("/save-webhook-rule"), EmptyResponse]
    public static async Task Handle(SaveWebhookRuleApi.Command command, IDocumentSession session)
    {
        session.Store(
            WebhookRuleWrites.Normalize(
                command.Id,
                command.Event,
                command.Owner,
                command.Repo,
                command.TargetKind,
                command.WorkflowId,
                command.Data,
                command.PayloadField,
                command.Actions
            )
        );
        await session.SaveChangesAsync();
    }
}
