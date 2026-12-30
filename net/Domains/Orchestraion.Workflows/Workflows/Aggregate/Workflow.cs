using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Events;

namespace Orchestraion.Workflows.Aggregate;

public class Workflow
{
    public sealed record VersionRef(Guid VersionId, long Sequence, string CommitSha);

    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required WorkflowSourceRef Source { get; set; }
    public List<VersionRef> Versions { get; set; } = [];
    public Guid? PublishedVersionId { get; set; }
    public bool IsDeleted { get; set; }

    public VersionRef? Head => Versions.Count == 0 ? null : Versions[^1];

    public long HeadSequence => Head?.Sequence ?? 0;

    public void Apply(WorkflowRegistered e)
    {
        Id = e.Id;
        Name = e.Name;
        Source = e.Source;
        IsDeleted = false;
    }

    public void Apply(WorkflowSourceChanged e)
    {
        Source = e.Source;
    }

    public void Apply(WorkflowVersionRecorded e)
    {
        Name = e.Name;
        Versions.Add(new VersionRef(e.VersionId, e.Sequence, e.CommitSha));
    }

    public void Apply(WorkflowPublished e)
    {
        PublishedVersionId = e.VersionId;
    }

    public void Apply(WorkflowDeleted _)
    {
        IsDeleted = true;
    }
}
