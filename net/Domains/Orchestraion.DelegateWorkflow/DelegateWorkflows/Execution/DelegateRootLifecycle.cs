using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.WorkItems.Contracts;

namespace Orchestraion.DelegateWorkflow.Execution;

/// <summary>Tracked-status and metadata transitions on a delegate root work item.</summary>
public static class DelegateRootLifecycle
{
    extension(IOrchestraionBus bus)
    {
        public async Task<GetTrackedWorkItemApi.Response?> TryGetTracked(Guid id)
        {
            try
            {
                return await bus.Request<GetTrackedWorkItemApi.Query, GetTrackedWorkItemApi.Response>(
                    new GetTrackedWorkItemApi.Query { Id = id }
                );
            }
            catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
            {
                return null;
            }
        }

        public async Task<GetWorkItemApi.Response?> TryGetLedger(Guid id)
        {
            try
            {
                return await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
                    new GetWorkItemApi.Query { Id = id }
                );
            }
            catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
            {
                return null;
            }
        }

        public Task ReplaceMetadata(Guid id, JsonObject metadata, string reason) =>
            bus.Request<ReplaceWorkItemMetadataApi.Command, Unit>(
                new ReplaceWorkItemMetadataApi.Command
                {
                    Id = id,
                    Metadata = metadata,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = reason,
                }
            );

        public Task BeginExecuting(Guid id) =>
            bus.Request<BeginExecutingTrackedWorkItemApi.Command, Unit>(
                new BeginExecutingTrackedWorkItemApi.Command
                {
                    Id = id,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = "begin delegate workflow execution",
                    Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Pending },
                }
            );

        public Task SucceedRoot(Guid id, string reason) =>
            bus.Request<SucceedExecutingTrackedWorkItemApi.Command, Unit>(
                new SucceedExecutingTrackedWorkItemApi.Command
                {
                    Id = id,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = reason,
                    Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Executing },
                }
            );

        public async Task FailRoot(Guid id, string reason)
        {
            var tracked = await bus.TryGetTracked(id);
            if (tracked is null)
            {
                return;
            }

            if (tracked.Status == TrackedWorkItemStatuses.Pending)
            {
                await bus.BeginExecuting(id);
            }
            else if (tracked.Status != TrackedWorkItemStatuses.Executing)
            {
                return;
            }

            await bus.Request<FailExecutingTrackedWorkItemApi.Command, Unit>(
                new FailExecutingTrackedWorkItemApi.Command
                {
                    Id = id,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = reason,
                    Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Executing },
                }
            );
        }

        public async Task CancelRootIfExecuting(Guid id, string actor, string reason)
        {
            var tracked = await bus.TryGetTracked(id);
            if (tracked?.Status != TrackedWorkItemStatuses.Executing)
            {
                return;
            }

            await bus.Request<ApplyCancelTrackedWorkItemApi.Command, Unit>(
                new ApplyCancelTrackedWorkItemApi.Command
                {
                    Id = id,
                    Actor = actor,
                    Reason = reason,
                    Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Executing },
                }
            );
        }
    }

    public static bool IsTerminal(string status) =>
        status
            is TrackedWorkItemStatuses.Succeeded
                or TrackedWorkItemStatuses.Failed
                or TrackedWorkItemStatuses.Canceled;
}
