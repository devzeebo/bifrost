using Orchestraion.Secrets.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.Secrets.Projections;

public class SecretIndex : SingleStreamProjection<SecretIndex.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public Guid? ProjectId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
        public bool IsDeleted { get; init; }
    }

    public Model Create(SecretCreated e) =>
        new()
        {
            Id = e.Id,
            Name = e.Name,
            ProjectId = e.ProjectId,
            CreatedAt = e.CreatedAt,
            UpdatedAt = e.CreatedAt,
        };

    public Model Apply(SecretRenamed e, Model view) =>
        view with
        {
            Name = e.Name,
            UpdatedAt = e.UpdatedAt,
        };

    public Model Apply(SecretValueChanged e, Model view) => view with { UpdatedAt = e.UpdatedAt };

    public Model Apply(SecretDeleted _, Model view) => view with { IsDeleted = true };
}
