using Orchestraion.Projects.Events;
using JasperFx.Events;
using Marten.Events.Projections;

namespace Orchestraion.Repositories.Projections;

/// <summary>Which projects link a repository, derived from project link events.</summary>
public class RepositoryProjects : MultiStreamProjection<RepositoryProjects.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public IReadOnlyList<Guid> ProjectIds { get; init; } = [];
    }

    public RepositoryProjects()
    {
        Name = nameof(RepositoryProjects);

        Identity<RepositoryLinked>(e => e.RepositoryId);
        Identity<RepositoryUnlinked>(e => e.RepositoryId);
    }

    public override Model? Evolve(Model? snapshot, Guid id, IEvent e)
    {
        var current = snapshot ?? new Model { Id = id };
        return e.Data switch
        {
            RepositoryLinked linked when !current.ProjectIds.Contains(linked.ProjectId) =>
                current with
                {
                    ProjectIds = [.. current.ProjectIds, linked.ProjectId],
                },
            RepositoryUnlinked unlinked => current with
            {
                ProjectIds = [.. current.ProjectIds.Where(x => x != unlinked.ProjectId)],
            },
            _ => current,
        };
    }
}
