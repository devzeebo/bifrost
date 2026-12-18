using Bifrost.MessageBus;

namespace Bifrost.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class SyncDelegateWorkflowApi
{
    /// <summary>Records commits made outside Bifrost as new unpublished versions.</summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
