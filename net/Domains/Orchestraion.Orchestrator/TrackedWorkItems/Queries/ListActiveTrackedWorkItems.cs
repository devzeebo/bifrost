using Orchestraion.Orchestrator.Contracts;
using Orchestraion.TrackedWorkItems.Projections;
using Marten;

namespace Orchestraion.TrackedWorkItems.Queries;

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

        var rootIds = items.Select(i => (Guid?)i.Id).ToList();
        var children = rootIds.Count == 0
            ? []
            : await session
                .Query<TrackedWorkItemView.Model>()
                .Where(i =>
                    rootIds.Contains(i.RootWorkItemId)
                    && i.Status == TrackedWorkItemStatuses.Executing
                )
                .ToListAsync();
        var childrenByRoot = children
            .Where(c => c.WaitingGates.Count > 0)
            .ToLookup(c => c.RootWorkItemId!.Value);

        return new ListActiveTrackedWorkItemsApi.Response
        {
            Items = items
                .Select(i => new ListActiveTrackedWorkItemsApi.Item
                {
                    Id = i.Id,
                    Status = i.Status,
                    HolderId = i.HolderId,
                    Title = i.Title,
                    Subtitle = i.Subtitle,
                    StatusChangedAt = i.StatusChangedAt,
                    CurrentStep = i.CurrentStep,
                    WaitingGates =
                    [
                        .. Gates(i),
                        .. childrenByRoot[i.Id].SelectMany(Gates),
                    ],
                })
                .ToList(),
        };
    }

    static IEnumerable<TrackedWorkItemWaitingGate> Gates(TrackedWorkItemView.Model item) =>
        item.WaitingGates.Select(g => new TrackedWorkItemWaitingGate
        {
            WorkItemId = item.Id,
            WorkItemTitle = item.Title,
            GateNodeId = g.GateNodeId,
            GateName = g.GateName,
            StoppedAt = g.StoppedAt,
        });
}
