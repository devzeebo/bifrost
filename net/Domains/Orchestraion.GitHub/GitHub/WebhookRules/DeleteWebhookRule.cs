using Orchestraion.GitHub.Documents;
using Marten;
using Wolverine.Http;

namespace Orchestraion.GitHub.WebhookRules;

public static class DeleteWebhookRuleHandler
{
    public static async Task Validate(DeleteWebhookRuleApi.Command command, IQuerySession session)
    {
        if (await session.LoadAsync<WebhookRule>(command.Id) is null)
        {
            throw new NotFoundException($"Webhook rule {command.Id} not found.");
        }
    }

    [WolverinePost("/delete-webhook-rule"), EmptyResponse]
    public static async Task Handle(DeleteWebhookRuleApi.Command command, IDocumentSession session)
    {
        session.Delete<WebhookRule>(command.Id);
        await session.SaveChangesAsync();
    }
}
