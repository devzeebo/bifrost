using Orchestraion.Secrets.Events;
using JasperFx.Events;
using Marten.Events.Projections;

namespace Orchestraion.Secrets.Projections;

/// <summary>Lookup from scope+name to the secret that currently owns it.</summary>
public class SecretByName : MultiStreamProjection<SecretByName.Model, string>
{
    public class Model
    {
        public string Id { get; set; } = "";
        public Guid SecretId { get; set; }
        public bool IsActive { get; set; }
    }

    public SecretByName()
    {
        Name = nameof(SecretByName);

        Identity<SecretCreated>(e => SecretNames.Key(e.ProjectId, e.Name));
        Identities<SecretRenamed>(e =>
            Distinct(SecretNames.Key(e.ProjectId, e.PreviousName), SecretNames.Key(e.ProjectId, e.Name))
        );
        Identity<SecretDeleted>(e => SecretNames.Key(e.ProjectId, e.Name));
    }

    public override Model? Evolve(Model? snapshot, string id, IEvent e) =>
        e.Data switch
        {
            SecretCreated created => Owned(id, created.Id),
            SecretRenamed renamed when id == SecretNames.Key(renamed.ProjectId, renamed.Name) =>
                Owned(id, StreamId(e)),
            SecretRenamed renamed => Released(snapshot, id, StreamId(e)),
            SecretDeleted deleted => Released(snapshot, id, StreamId(e)),
            _ => snapshot,
        };

    static Model Owned(string id, Guid secretId) =>
        new()
        {
            Id = id,
            SecretId = secretId,
            IsActive = true,
        };

    static Model Released(Model? snapshot, string id, Guid secretId) =>
        new()
        {
            Id = id,
            SecretId = snapshot?.SecretId ?? secretId,
            IsActive = false,
        };

    static Guid StreamId(IEvent e) => e.StreamId;

    static IReadOnlyList<string> Distinct(params string[] keys) => keys.Distinct().ToArray();
}
