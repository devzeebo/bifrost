using System.Text.Json.Nodes;
using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

/// <summary>Creates the delegate root work item, tracks it, and starts routing.</summary>
[BusAddress("delegate-workflows")]
public static class CreateAttachedDelegateWorkItemApi
{
    public sealed record Command
    {
        public required Guid WorkItemId { get; init; }
        public required Guid DelegateWorkflowId { get; init; }
        public required JsonNode Data { get; init; }

        /// <summary>Optional relative workspace exposed to transformers as <c>input.workspace</c>.</summary>
        public string? Workspace
        {
            get;
            init => field = ContractText.Workspace(value);
        }

        public required string Status
        {
            get;
            init => field = ContractText.Required(value, "Status").ToLowerInvariant();
        }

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
