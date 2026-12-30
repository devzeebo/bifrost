using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Projections;
using Marten;

namespace Orchestraion.Workflows.Queries;

public static class ListWorkflowsHandler
{
    [WolverineQuery("/list-workflows")]
    public static async Task<ListWorkflowsApi.Response> Handle(
        ListWorkflowsApi.Query query,
        IQuerySession session
    )
    {
        var items = await session
            .Query<WorkflowIndex.Model>()
            .Where(x => !x.IsDeleted)
            .ToListAsync();
        return new ListWorkflowsApi.Response
        {
            Items =
            [
                .. items
                    .OrderBy(x => x.Name)
                    .Select(x => new ListWorkflowsApi.Response.Item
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
