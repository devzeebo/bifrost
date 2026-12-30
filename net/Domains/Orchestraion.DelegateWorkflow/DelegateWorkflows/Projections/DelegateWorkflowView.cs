using Orchestraion.DelegateWorkflow.Events;
using JasperFx.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.DelegateWorkflow.Projections;

public class DelegateWorkflowView : SingleStreamProjection<DelegateWorkflowView.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public required DelegateWorkflowSourceRef Source { get; init; }
        public Guid? HeadVersionId { get; init; }
        public long HeadVersion { get; init; }
        public Guid? PublishedVersionId { get; init; }
        public long? PublishedVersion { get; init; }
        public bool IsDeleted { get; init; }
    }

    public Model Create(IEvent<DelegateWorkflowRegistered> e) =>
        new()
        {
            Id = e.Data.Id,
            Name = e.Data.Name,
            Source = e.Data.Source,
        };

    public Model Apply(DelegateWorkflowSourceChanged e, Model view) =>
        view with
        {
            Source = e.Source,
        };

    public Model Apply(DelegateWorkflowVersionRecorded e, Model view) =>
        view with
        {
            Name = e.Name,
            HeadVersionId = e.VersionId,
            HeadVersion = e.Sequence,
        };

    public Model Apply(DelegateWorkflowPublished e, Model view) =>
        view with
        {
            PublishedVersionId = e.VersionId,
            PublishedVersion = e.Sequence,
        };

    public Model Apply(DelegateWorkflowDeleted _, Model view) => view with { IsDeleted = true };
}
