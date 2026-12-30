using Orchestraion.DelegateWorkflow.Events;
using Marten.Events.Projections;

namespace Orchestraion.DelegateWorkflow.Projections;

public class DelegateWorkflowVersionView
    : MultiStreamProjection<DelegateWorkflowVersionView.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public Guid DelegateWorkflowId { get; init; }
        public long Sequence { get; init; }
        public required DelegateWorkflowSourceRef Source { get; init; }
        public required string CommitSha { get; init; }
        public required string Name { get; init; }
        public required string Message { get; init; }
        public required string Author { get; init; }
        public DateTimeOffset CommittedAt { get; init; }
    }

    public DelegateWorkflowVersionView()
    {
        Name = nameof(DelegateWorkflowVersionView);
        Identity<DelegateWorkflowVersionRecorded>(e => e.VersionId);
    }

    public Model Create(DelegateWorkflowVersionRecorded e) =>
        new()
        {
            Id = e.VersionId,
            DelegateWorkflowId = e.DelegateWorkflowId,
            Sequence = e.Sequence,
            Source = e.Source,
            CommitSha = e.CommitSha,
            Name = e.Name,
            Message = e.Message,
            Author = e.Author,
            CommittedAt = e.CommittedAt,
        };
}
