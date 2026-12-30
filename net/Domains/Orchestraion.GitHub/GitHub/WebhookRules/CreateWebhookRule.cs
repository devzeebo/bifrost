using Orchestraion.GitHub.Documents;
using Marten;
using Wolverine.Http;

namespace Orchestraion.GitHub.WebhookRules;

public static class CreateWebhookRuleHandler
{
    public static async Task Validate(CreateWebhookRuleApi.Command command, IQuerySession session)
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

        if (await session.LoadAsync<WebhookRule>(command.Id) is not null)
        {
            throw new CommandValidationException($"Webhook rule {command.Id} already exists.");
        }
    }

    [WolverinePost("/create-webhook-rule"), EmptyResponse]
    public static async Task Handle(CreateWebhookRuleApi.Command command, IDocumentSession session)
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
