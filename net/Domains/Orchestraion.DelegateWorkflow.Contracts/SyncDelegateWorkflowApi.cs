using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class SyncDelegateWorkflowApi
{
    /// <summary>Records commits made outside OrchestrAIon as new unpublished versions.</summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
