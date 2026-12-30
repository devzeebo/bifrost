using Orchestraion.Projects.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.Projects.Projections;

public class ProjectView : SingleStreamProjection<ProjectView.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public string Description { get; init; } = "";
        public bool IsArchived { get; init; }
        public IReadOnlyList<Guid> RepositoryIds { get; init; } = [];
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

    public Model Apply(RepositoryLinked e, Model view) =>
        view.RepositoryIds.Contains(e.RepositoryId)
            ? view
            : view with
            {
                RepositoryIds = [.. view.RepositoryIds, e.RepositoryId],
            };

    public Model Apply(RepositoryUnlinked e, Model view) =>
        view with
        {
            RepositoryIds = [.. view.RepositoryIds.Where(x => x != e.RepositoryId)],
        };
}
