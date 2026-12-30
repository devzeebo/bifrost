using Orchestraion.DelegateWorkflow.Projections;
using Marten;

namespace Orchestraion.DelegateWorkflow.Queries;

public static class ListDelegateWorkflowVersionsHandler
{
    [WolverineQuery("/list-delegate-workflow-versions/{id}")]
    public static Task<ListDelegateWorkflowVersionsApi.Response> Get(Guid id, IQuerySession session) =>
        Handle(new ListDelegateWorkflowVersionsApi.Query { Id = id }, session);

    public static async Task<ListDelegateWorkflowVersionsApi.Response> Handle(
        ListDelegateWorkflowVersionsApi.Query query,
        IQuerySession session
    )
    {
        var view = await session.LoadAsync<DelegateWorkflowView.Model>(query.Id);
        if (view is null || view.IsDeleted)
        {
            throw new NotFoundException($"Delegate workflow {query.Id} not found.");
        }

        var versions = await session
            .Query<DelegateWorkflowVersionView.Model>()
            .Where(x => x.DelegateWorkflowId == query.Id)
            .ToListAsync();

        return new ListDelegateWorkflowVersionsApi.Response
        {
            Id = view.Id,
            Source = view.Source,
            Items =
            [
                .. versions
                    .OrderByDescending(x => x.Sequence)
                    .Select(x => new ListDelegateWorkflowVersionsApi.Response.Item
                    {
                        VersionId = x.Id,
                        Version = x.Sequence,
                        CommitSha = x.CommitSha,
                        Name = x.Name,
                        Message = x.Message,
                        Author = x.Author,
                        CommittedAt = x.CommittedAt,
                        IsPublished = view.PublishedVersionId == x.Id,
                        IsHead = view.HeadVersionId == x.Id,
                    }),
            ],
        };
    }
}
