using Orchestraion.WorkItems.Projections;
using Marten;

namespace Orchestraion.WorkItems.Queries;

public static class ListWorkItemsHandler
{
    [WolverineQuery("/list-work-items")]
    public static async Task<ListWorkItemsApi.Response> Handle(
        ListWorkItemsApi.Query query,
        IQuerySession session
    )
    {
        var items = session.Query<WorkItemIndex.Model>().Where(x => !x.IsDeleted);

        if (query.Status is not null)
        {
            WorkItemStatus status = query.Status;
            items = items.Where(x => x.Status == status.Value);
        }

        var list = await items.ToListAsync();
        if (query.Metadata is { Count: > 0 } metadata)
        {
            list = [.. list.Where(x => x.Metadata.MatchesPartial(metadata))];
        }

        return new ListWorkItemsApi.Response
        {
            Items =
            [
                .. list.Select(x => new ListWorkItemsApi.Response.Item
                {
                    Id = x.Id,
                    Status = x.Status,
                    IsDeleted = x.IsDeleted,
                }),
            ],
        };
    }
}
