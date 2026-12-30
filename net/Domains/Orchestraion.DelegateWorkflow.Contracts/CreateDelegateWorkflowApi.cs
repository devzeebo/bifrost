using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class CreateDelegateWorkflowApi
{
    /// <summary>
    /// Creates a repository-backed delegate workflow. With <see cref="Nodes"/> the service writes the
    /// first commit to <see cref="Source"/>; without, <see cref="Source"/> must name an existing
    /// delegate workflow directory, which is registered and synced.
    /// </summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public string Name { get; init; } = "";
        public IReadOnlyList<DelegateWorkflowNode>? Nodes { get; init; }
        public IReadOnlyList<DelegateWorkflowConnection> Connections { get; init; } = [];
        public required DelegateWorkflowSourceRef Source { get; init; }
    }
}
