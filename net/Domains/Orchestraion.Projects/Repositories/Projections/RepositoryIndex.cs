using Orchestraion.Repositories.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.Repositories.Projections;

public class RepositoryIndex : SingleStreamProjection<RepositoryIndex.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public required string Url { get; init; }
        public required string DefaultBranch { get; init; }
        public bool IsRemoved { get; init; }
    }

    public Model Create(RepositoryRegistered e) =>
        new()
        {
            Id = e.Id,
            Name = e.Name,
            Url = e.Url,
            DefaultBranch = e.DefaultBranch,
        };

    public Model Apply(RepositoryUpdated e, Model view) =>
        view with
        {
            Name = e.Name,
            Url = e.Url,
            DefaultBranch = e.DefaultBranch,
        };

    public Model Apply(RepositoryRemoved _, Model view) => view with { IsRemoved = true };
}
