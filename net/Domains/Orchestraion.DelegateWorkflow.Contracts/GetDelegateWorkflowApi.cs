using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class GetDelegateWorkflowApi
{
    public sealed record Query
    {
        public required Guid Id { get; init; }

        /// <summary>
        /// <c>published</c> (default; falls back to head), <c>head</c>, a version id, a version number,
        /// or a commit SHA (or unique prefix).
        /// </summary>
        public string? Ref { get; init; }
    }

    public sealed record Response
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public required long Version { get; init; }
        public required IReadOnlyList<DelegateWorkflowNode> Nodes { get; init; }
        public required IReadOnlyList<DelegateWorkflowConnection> Connections { get; init; }
        public string? CommitSha { get; init; }
        public Guid? VersionId { get; init; }
        public bool IsPublished { get; init; }
        public required DelegateWorkflowSourceRef Source { get; init; }
    }
}
