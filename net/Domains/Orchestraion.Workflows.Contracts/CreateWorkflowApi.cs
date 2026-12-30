using Orchestraion.MessageBus;

namespace Orchestraion.Workflows.Contracts;

[BusAddress("workflows")]
public static class CreateWorkflowApi
{
    /// <summary>
    /// Creates a repository-backed workflow. With <see cref="Nodes"/> the service writes the first
    /// commit to <see cref="Source"/>; without <see cref="Nodes"/>, <see cref="Source"/> must name an
    /// existing workflow directory, which is registered and synced.
    /// </summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public string Name { get; init; } = "";
        public IReadOnlyList<WorkflowNode>? Nodes { get; init; }
        public IReadOnlyList<WorkflowConnection> Connections { get; init; } = [];
        public required WorkflowSourceRef Source { get; init; }
    }
}
