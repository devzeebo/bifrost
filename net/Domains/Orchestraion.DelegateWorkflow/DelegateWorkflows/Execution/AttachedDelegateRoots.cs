using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.WorkItems.Contracts;

namespace Orchestraion.DelegateWorkflow.Execution;

public static class AttachedDelegateRoots
{
    /// <summary>Tracks a delegate root without worker dispatch; the delegate runtime drives it.</summary>
    public static async Task Track(IOrchestraionBus bus, Guid workItemId, string reason)
    {
        try
        {
            await bus.Request<CreateTrackedWorkItemApi.Command, Unit>(
                new CreateTrackedWorkItemApi.Command
                {
                    Id = workItemId,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = reason,
                    ScheduleDispatch = false,
                }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.Validation)
        {
            throw new CommandValidationException(ex.Error.Message);
        }
    }
}
