using Orchestraion.Repositories.Events;
using JasperFx.Events;
using Marten.Events.Projections;

namespace Orchestraion.Repositories.Projections;

/// <summary>Lookup from normalized repository URL to the repository that currently owns it.</summary>
public class RepositoryByUrl : MultiStreamProjection<RepositoryByUrl.Model, string>
{
    public class Model
    {
        public string Id { get; set; } = "";
        public Guid RepositoryId { get; set; }
        public bool IsActive { get; set; }
    }

    public RepositoryByUrl()
    {
        Name = nameof(RepositoryByUrl);

        Identity<RepositoryRegistered>(e => e.Url);
        Identities<RepositoryUpdated>(e => Distinct(e.PreviousUrl, e.Url));
        Identity<RepositoryRemoved>(e => e.Url);
    }

    public override Model? Evolve(Model? snapshot, string id, IEvent e) =>
        e.Data switch
        {
            RepositoryRegistered registered => Owned(id, registered.Id),
            RepositoryUpdated updated when id == updated.Url => Owned(id, updated.Id),
            RepositoryUpdated updated => Released(snapshot, id, updated.Id),
            RepositoryRemoved removed => Released(snapshot, id, removed.Id),
            _ => snapshot,
        };

    static Model Owned(string id, Guid repositoryId) =>
        new()
        {
            Id = id,
            RepositoryId = repositoryId,
            IsActive = true,
        };

    static Model Released(Model? snapshot, string id, Guid repositoryId) =>
        new()
        {
            Id = id,
            RepositoryId = snapshot?.RepositoryId ?? repositoryId,
            IsActive = false,
        };

    static IReadOnlyList<string> Distinct(params string[] urls) => urls.Distinct().ToArray();
}
