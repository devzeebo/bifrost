using Orchestraion.DelegateWorkflow.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.DelegateWorkflow.Projections;

public class DelegateWorkflowIndex : SingleStreamProjection<DelegateWorkflowIndex.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public bool IsDeleted { get; init; }
        public required DelegateWorkflowSourceRef Source { get; init; }
        public long HeadVersion { get; init; }
        public long? PublishedVersion { get; init; }
    }

    public Model Create(DelegateWorkflowRegistered e) =>
        new()
        {
            Id = e.Id,
            Name = e.Name,
            Source = e.Source,
        };

    public Model Apply(DelegateWorkflowSourceChanged e, Model view) =>
        view with
        {
            Source = e.Source,
            HeadVersion = 0,
            PublishedVersion = null,
        };

    public Model Apply(DelegateWorkflowVersionRecorded e, Model view) =>
        view with
        {
            Name = e.Name,
            HeadVersion = e.Sequence,
        };

    public Model Apply(DelegateWorkflowPublished e, Model view) =>
        view with
        {
            PublishedVersion = e.Sequence,
        };

    public Model Apply(DelegateWorkflowDeleted _, Model view) => view with { IsDeleted = true };
}
