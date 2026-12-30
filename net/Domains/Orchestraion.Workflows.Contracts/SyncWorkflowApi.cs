using Orchestraion.MessageBus;

namespace Orchestraion.Workflows.Contracts;

[BusAddress("workflows")]
public static class SyncWorkflowApi
{
    /// <summary>Records commits made to the workflow's ref outside OrchestrAIon as new unpublished versions.</summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
