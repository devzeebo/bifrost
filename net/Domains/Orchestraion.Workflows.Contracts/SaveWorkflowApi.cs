using Orchestraion.MessageBus;

namespace Orchestraion.Workflows.Contracts;

[BusAddress("workflows")]
public static class SaveWorkflowApi
{
    /// <summary>
    /// Commits a new version of the workflow to its repository. The version is recorded unpublished.
    /// </summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public required IReadOnlyList<WorkflowNode> Nodes { get; init; }
        public IReadOnlyList<WorkflowConnection> Connections { get; init; } = [];
        public required long ExpectedVersion { get; init; }
        public bool Overwrite { get; init; }
        public string? Message { get; init; }
    }
}
