using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

/// <summary>Tracks an already-created delegate root work item and starts routing.</summary>
[BusAddress("delegate-workflows")]
public static class StartAttachedDelegateWorkflowApi
{
    public sealed record Command
    {
        public required Guid WorkItemId { get; init; }

        public required string Actor
        {
            get;
            init => field = ContractText.Required(value, "Actor");
        }

        public required string Reason
        {
            get;
            init => field = ContractText.Required(value, "Reason");
        }
    }
}
