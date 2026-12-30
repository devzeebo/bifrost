using Orchestraion.DelegateWorkflow.Projections;
using Marten;

namespace Orchestraion.DelegateWorkflow.Queries;

public static class ListDelegateWorkflowsHandler
{
    [WolverineQuery("/list-delegate-workflows")]
    public static async Task<ListDelegateWorkflowsApi.Response> Handle(
        ListDelegateWorkflowsApi.Query query,
        IQuerySession session
    )
    {
        var items = await session
            .Query<DelegateWorkflowIndex.Model>()
            .Where(x => !x.IsDeleted)
            .ToListAsync();
        return new ListDelegateWorkflowsApi.Response
        {
            Items =
            [
                .. items
                    .OrderBy(x => x.Name)
                    .Select(x => new ListDelegateWorkflowsApi.Response.Item
                    {
                        Id = x.Id,
                        Name = x.Name,
                        Source = x.Source,
                        HeadVersion = x.HeadVersion,
                        PublishedVersion = x.PublishedVersion,
                        HasUnpublishedChanges = x.PublishedVersion != x.HeadVersion,
                    }),
            ],
        };
    }
}
