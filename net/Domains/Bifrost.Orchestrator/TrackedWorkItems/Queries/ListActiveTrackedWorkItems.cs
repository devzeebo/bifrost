using Bifrost.Orchestrator.Contracts;
using Bifrost.TrackedWorkItems.Projections;
using Marten;

namespace Bifrost.TrackedWorkItems.Queries;

public static class ListActiveTrackedWorkItemsHandler
{
    [WolverineQuery("/list-active-tracked-work-items")]
    public static async Task<ListActiveTrackedWorkItemsApi.Response> Handle(
        ListActiveTrackedWorkItemsApi.Query _,
        IQuerySession session
    )
    {
        var items = await session
            .Query<TrackedWorkItemView.Model>()
            .Where(i =>
                i.RootWorkItemId == null
                && (
                    i.Status == TrackedWorkItemStatuses.Claimed
                    || i.Status == TrackedWorkItemStatuses.Running
                    || i.Status == TrackedWorkItemStatuses.Executing
                    || i.Status == TrackedWorkItemStatuses.NeedsAttention
                )
            )
            .ToListAsync();

        return new ListActiveTrackedWorkItemsApi.Response
        {
            Items = items
                .Select(i => new ListActiveTrackedWorkItemsApi.Item
                {
                    Id = i.Id,
                    Status = i.Status,
                    HolderId = i.HolderId,
                })
                .ToList(),
        };
    }
}
