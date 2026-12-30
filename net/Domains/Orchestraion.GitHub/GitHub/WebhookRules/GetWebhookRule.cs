using Orchestraion.GitHub.Documents;
using Marten;
using Wolverine.Http;

namespace Orchestraion.GitHub.WebhookRules;

public static class GetWebhookRuleHandler
{
    [WolverineQuery("/get-webhook-rule/{id}")]
    public static Task<WebhookRuleResponse> Get(Guid id, IQuerySession session) =>
        Handle(new GetWebhookRuleApi.Query { Id = id }, session);

    public static async Task<WebhookRuleResponse> Handle(
        GetWebhookRuleApi.Query query,
        IQuerySession session
    )
    {
        var rule = await session.LoadAsync<WebhookRule>(query.Id);
        if (rule is null)
        {
            throw new NotFoundException($"Webhook rule {query.Id} not found.");
        }

        return WebhookRuleWrites.ToResponse(rule);
    }
}
