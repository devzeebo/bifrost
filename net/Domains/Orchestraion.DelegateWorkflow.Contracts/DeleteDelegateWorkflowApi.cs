using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class DeleteDelegateWorkflowApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
