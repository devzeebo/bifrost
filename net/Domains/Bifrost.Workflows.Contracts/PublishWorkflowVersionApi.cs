using Bifrost.MessageBus;

namespace Bifrost.Workflows.Contracts;

[BusAddress("workflows")]
public static class PublishWorkflowVersionApi
{
    /// <summary>Marks a version as the published ("prod") version of the workflow.</summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required Guid VersionId { get; init; }
    }
}
