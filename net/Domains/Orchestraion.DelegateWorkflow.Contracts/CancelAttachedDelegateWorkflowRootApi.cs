using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

/// <summary>Cancels a delegate root and the sub-workflow run it has in flight.</summary>
[BusAddress("delegate-workflows")]
public static class CancelAttachedDelegateWorkflowRootApi
{
    public sealed record Command
    {
        public required Guid RootWorkItemId { get; init; }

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
