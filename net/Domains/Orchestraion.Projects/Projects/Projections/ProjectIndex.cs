using Orchestraion.Projects.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.Projects.Projections;

public class ProjectIndex : SingleStreamProjection<ProjectIndex.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public string Description { get; init; } = "";
        public bool IsArchived { get; init; }
        public int RepositoryCount { get; init; }
    }

    public Model Create(ProjectCreated e) =>
        new()
        {
            Id = e.Id,
            Name = e.Name,
            Description = e.Description,
        };

    public Model Apply(ProjectRenamed e, Model view) => view with { Name = e.Name };

    public Model Apply(ProjectDescriptionChanged e, Model view) =>
        view with
        {
            Description = e.Description,
        };

    public Model Apply(ProjectArchived _, Model view) => view with { IsArchived = true };

    public Model Apply(ProjectRestored _, Model view) => view with { IsArchived = false };

    public Model Apply(RepositoryLinked _, Model view) =>
        view with
        {
            RepositoryCount = view.RepositoryCount + 1,
        };

    public Model Apply(RepositoryUnlinked _, Model view) =>
        view with
        {
            RepositoryCount = Math.Max(0, view.RepositoryCount - 1),
        };
}
