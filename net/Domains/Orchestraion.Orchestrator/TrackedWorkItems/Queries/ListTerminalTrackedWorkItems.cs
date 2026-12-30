using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Projections;
using Marten;

namespace Orchestraion.TrackedWorkItems.Queries;

public static class ListTerminalTrackedWorkItemsHandler
{
    [WolverineQuery("/list-terminal-tracked-work-items")]
    public static async Task<ListTerminalTrackedWorkItemsApi.Response> Handle(
        ListTerminalTrackedWorkItemsApi.Query _,
        IQuerySession session
    )
    {
        const int maxItems = 100;
        var items = await session
            .Query<TrackedWorkItemView.Model>()
            .Where(i =>
                i.RootWorkItemId == null
                && !i.Hidden
                && (
                    i.Status == TrackedWorkItemStatuses.Succeeded
                    || i.Status == TrackedWorkItemStatuses.Failed
                    || i.Status == TrackedWorkItemStatuses.Canceled
                )
            )
            .OrderByDescending(i => i.CompletedAt)
            .Take(maxItems)
            .ToListAsync();

        return new ListTerminalTrackedWorkItemsApi.Response
        {
            Items = items
                .Select(i => new ListTerminalTrackedWorkItemsApi.Item
                {
                    Id = i.Id,
                    Status = i.Status,
                    HolderId = i.HolderId,
                    CompletedAt = i.CompletedAt,
                    Title = i.Title,
                    Subtitle = i.Subtitle,
                    StatusChangedAt = i.StatusChangedAt,
                })
                .ToList(),
        };
    }
}
