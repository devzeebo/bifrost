using Orchestraion.MessageBus;

namespace Orchestraion.Workflows.Contracts;

[BusAddress("workflows")]
public static class SetWorkflowSourceApi
{
    /// <summary>
    /// Repoints a workflow at a different repository, subpath, or ref. The newest commit at the new
    /// location is recorded as a new unpublished version.
    /// </summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required WorkflowSourceRef Source { get; init; }
    }
}
