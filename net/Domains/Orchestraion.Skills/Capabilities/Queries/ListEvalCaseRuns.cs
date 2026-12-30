using Orchestraion.Capabilities.Evals;
using Orchestraion.Skills.Contracts;
using Marten;

namespace Orchestraion.Capabilities.Queries;

public static class ListEvalCaseRunsHandler
{
    [WolverineQuery("/list-eval-case-runs/{capabilityId}/{evalId}")]
    public static Task<ListEvalCaseRunsApi.Response> Get(
        Guid capabilityId,
        Guid evalId,
        IQuerySession session
    ) =>
        Handle(
            new ListEvalCaseRunsApi.Query { CapabilityId = capabilityId, EvalId = evalId },
            session
        );

    public static async Task<ListEvalCaseRunsApi.Response> Handle(
        ListEvalCaseRunsApi.Query query,
        IQuerySession session
    )
    {
        const int maxItems = 100;
        var items = await session
            .Query<EvalCaseRunDocument>()
            .Where(r => r.CapabilityId == query.CapabilityId && r.EvalId == query.EvalId)
            .OrderByDescending(r => r.StartedAt)
            .Take(maxItems)
            .ToListAsync();

        return new ListEvalCaseRunsApi.Response
        {
            Items = items.Select(EvalRunMapper.ToSummary).ToList(),
        };
    }
}
