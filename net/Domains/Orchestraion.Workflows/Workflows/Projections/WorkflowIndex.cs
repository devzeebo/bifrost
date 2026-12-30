using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.Workflows.Projections;

public class WorkflowIndex : SingleStreamProjection<WorkflowIndex.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public bool IsDeleted { get; init; }
        public required WorkflowSourceRef Source { get; init; }
        public long HeadVersion { get; init; }
        public long? PublishedVersion { get; init; }
    }

    public Model Create(WorkflowRegistered e) =>
        new()
        {
            Id = e.Id,
            Name = e.Name,
            Source = e.Source,
        };

    public Model Apply(WorkflowSourceChanged e, Model view) =>
        view with
        {
            Source = e.Source,
            HeadVersion = 0,
            PublishedVersion = null,
        };

    public Model Apply(WorkflowVersionRecorded e, Model view) =>
        view with
        {
            Name = e.Name,
            HeadVersion = e.Sequence,
        };

    public Model Apply(WorkflowPublished e, Model view) =>
        view with
        {
            PublishedVersion = e.Sequence,
        };

    public Model Apply(WorkflowDeleted _, Model view) => view with { IsDeleted = true };
}
