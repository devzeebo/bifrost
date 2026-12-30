using Orchestraion.MessageBus;

namespace Orchestraion.Workflows.Contracts;

[BusAddress("workflows")]
public static class GetWorkflowApi
{
    public sealed record Query
    {
        public required Guid Id { get; init; }

        /// <summary>
        /// <c>published</c> (default; falls back to head when nothing is published), <c>head</c>, a
        /// version id, a version number, or a commit SHA (or unique prefix).
        /// </summary>
        public string? Ref { get; init; }
    }

    public sealed record Response
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }

        /// <summary>Per-workflow version number of the returned commit.</summary>
        public required long Version { get; init; }

        public required IReadOnlyList<WorkflowNode> Nodes { get; init; }
        public required IReadOnlyList<WorkflowConnection> Connections { get; init; }
        public string? CommitSha { get; init; }
        public Guid? VersionId { get; init; }
        public bool IsPublished { get; init; }
        public required WorkflowSourceRef Source { get; init; }
    }
}
