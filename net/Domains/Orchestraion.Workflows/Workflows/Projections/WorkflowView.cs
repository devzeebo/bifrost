using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Events;
using JasperFx.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.Workflows.Projections;

public class WorkflowView : SingleStreamProjection<WorkflowView.Model, Guid>
{
    public const int CurrentSchemaVersion = 3;

    public sealed record Model
    {
        public Guid Id { get; init; }
        public int SchemaVersion { get; init; }
        public required string Name { get; init; }
        public required WorkflowSourceRef Source { get; init; }
        public Guid? HeadVersionId { get; init; }
        public long HeadVersion { get; init; }
        public Guid? PublishedVersionId { get; init; }
        public long? PublishedVersion { get; init; }
        public bool IsDeleted { get; init; }
    }

    public Model Create(IEvent<WorkflowRegistered> e) =>
        new()
        {
            Id = e.Data.Id,
            SchemaVersion = CurrentSchemaVersion,
            Name = e.Data.Name,
            Source = e.Data.Source,
        };

    public Model Apply(WorkflowSourceChanged e, Model view) =>
        view with
        {
            Source = e.Source,
        };

    public Model Apply(WorkflowVersionRecorded e, Model view) =>
        view with
        {
            Name = e.Name,
            HeadVersionId = e.VersionId,
            HeadVersion = e.Sequence,
        };

    public Model Apply(WorkflowPublished e, Model view) =>
        view with
        {
            PublishedVersionId = e.VersionId,
            PublishedVersion = e.Sequence,
        };

    public Model Apply(WorkflowDeleted _, Model view) => view with { IsDeleted = true };
}
