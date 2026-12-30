using Orchestraion.GitHub.Documents;
using Marten;
using Wolverine.Http;

namespace Orchestraion.GitHub.WebhookRules;

public static class ListWebhookRulesHandler
{
    [WolverineQuery("/list-webhook-rules")]
    public static async Task<ListWebhookRulesApi.Response> Handle(
        ListWebhookRulesApi.Query query,
        IQuerySession session
    )
    {
        var items = await session.Query<WebhookRule>().ToListAsync();
        return new ListWebhookRulesApi.Response
        {
            Items =
            [
                .. items
                    .OrderBy(x => x.Event)
                    .ThenBy(x => x.Owner)
                    .ThenBy(x => x.Repo)
                    .ThenBy(x => x.Id)
                    .Select(WebhookRuleWrites.ToResponse),
            ],
        };
    }
}
