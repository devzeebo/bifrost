using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class SaveDelegateWorkflowApi
{
    /// <summary>Commits a new version to the repository. The version is recorded unpublished.</summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public required IReadOnlyList<DelegateWorkflowNode> Nodes { get; init; }
        public IReadOnlyList<DelegateWorkflowConnection> Connections { get; init; } = [];
        public required long ExpectedVersion { get; init; }
        public bool Overwrite { get; init; }
        public string? Message { get; init; }
    }
}
