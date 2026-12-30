using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Events;
using Marten.Events.Projections;

namespace Orchestraion.Workflows.Projections;

public class WorkflowVersionView : MultiStreamProjection<WorkflowVersionView.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public Guid WorkflowId { get; init; }
        public long Sequence { get; init; }
        public required WorkflowSourceRef Source { get; init; }
        public required string CommitSha { get; init; }
        public required string Name { get; init; }
        public required string Message { get; init; }
        public required string Author { get; init; }
        public DateTimeOffset CommittedAt { get; init; }
    }

    public WorkflowVersionView()
    {
        Name = nameof(WorkflowVersionView);
        Identity<WorkflowVersionRecorded>(e => e.VersionId);
    }

    public Model Create(WorkflowVersionRecorded e) =>
        new()
        {
            Id = e.VersionId,
            WorkflowId = e.WorkflowId,
            Sequence = e.Sequence,
            Source = e.Source,
            CommitSha = e.CommitSha,
            Name = e.Name,
            Message = e.Message,
            Author = e.Author,
            CommittedAt = e.CommittedAt,
        };
}
