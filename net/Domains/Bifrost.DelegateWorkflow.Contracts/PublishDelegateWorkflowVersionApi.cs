using Bifrost.MessageBus;

namespace Bifrost.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class PublishDelegateWorkflowVersionApi
{
    /// <summary>Marks a version as the published version that runs.</summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required Guid VersionId { get; init; }
    }
}
