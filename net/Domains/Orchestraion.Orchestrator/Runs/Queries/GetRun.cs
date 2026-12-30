using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Runs.Projections;
using Marten;

namespace Orchestraion.Runs.Queries;

public static class GetRunHandler
{
    [WolverineQuery("/get-run/{id}")]
    public static Task<GetRunApi.Response> Get(Guid id, IQuerySession session) =>
        Handle(new GetRunApi.Query { Id = id }, session);

    public static async Task<GetRunApi.Response> Handle(
        GetRunApi.Query query,
        IQuerySession session
    )
    {
        var run =
            await session.LoadAsync<RunView.Model>(query.Id)
            ?? throw new CommandValidationException($"Run {query.Id} not found.");

        return new GetRunApi.Response
        {
            Id = run.Id,
            WorkItemId = run.WorkItemId,
            Position = run.Position,
            CreatedAt = run.CreatedAt,
            Outcome = run.Outcome,
            OutcomeReason = run.OutcomeReason,
            Data = run.Data,
            Metadata = run.Metadata,
        };
    }
}
