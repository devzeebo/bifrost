using Bifrost.MessageBus;
using Bifrost.Orchestrator.Contracts;
using Bifrost.Rpc;
using Bifrost.Runs.Projections;
using Bifrost.TrackedWorkItems.Projections;
using Marten;

namespace Bifrost.TrackedWorkItems.Dispatch;

public static class DeliverClaimedWorkHandler
{
    public static async Task Handle(
        DeliverClaimedWork message,
        IQuerySession session,
        IBifrostBus bus,
        CancellationToken ct
    )
    {
        if (await ResolveDeliverableHolder(session, message, ct) is not { } workerId)
        {
            // Either the other leg (TrackedWorkItemClaimed or RunCreated) has not projected yet —
            // its cascade will re-run this handler when it commits — or the claim/run ended.
            return;
        }

        try
        {
            await bus.Request<ExecuteClaimedWorkApi.Command, Unit>(
                new ExecuteClaimedWorkApi.Command
                {
                    WorkItemId = message.WorkItemId,
                    WorkerId = workerId,
                    RunId = message.RunId,
                },
                ct
            );
        }
        catch (BusException) when (!ct.IsCancellationRequested)
        {
            // At-least-once: retry while the holder still holds the item and the run stays open.
            if (await ResolveDeliverableHolder(session, message, ct) is not null)
            {
                throw;
            }
        }
    }

    static async Task<Guid?> ResolveDeliverableHolder(
        IQuerySession session,
        DeliverClaimedWork message,
        CancellationToken ct
    )
    {
        var item = await session.LoadAsync<TrackedWorkItemView.Model>(message.WorkItemId, ct);
        if (
            item is null
            || item.HolderId is not { } holderId
            || (message.WorkerId is { } expectedWorkerId && holderId != expectedWorkerId)
            || item.Status is not (TrackedWorkItemStatuses.Claimed or TrackedWorkItemStatuses.Running)
            || (item.ClaimedRunId is { } claimedRunId && claimedRunId != message.RunId)
        )
        {
            return null;
        }

        var run = await session.LoadAsync<RunView.Model>(message.RunId, ct);
        if (run is null || run.WorkItemId != message.WorkItemId || run.Outcome is not null)
        {
            return null;
        }

        return holderId;
    }
}
