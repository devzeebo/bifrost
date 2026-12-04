using Bifrost.MessageBus;

namespace Bifrost.Workflows.Contracts;

[BusAddress("workflows")]
public static class SyncWorkflowApi
{
    /// <summary>Records commits made to the workflow's ref outside Bifrost as new unpublished versions.</summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
