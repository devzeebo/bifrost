using Orchestraion.DelegateWorkflow.Events;

namespace Orchestraion.DelegateWorkflow.Aggregate;

/// <summary>Structure and versions of a delegate workflow. Run state lives on work items.</summary>
public class DelegateWorkflowDefinition
{
    public sealed record VersionRef(Guid VersionId, long Sequence, string CommitSha);

    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required DelegateWorkflowSourceRef Source { get; set; }
    public List<VersionRef> Versions { get; set; } = [];
    public Guid? PublishedVersionId { get; set; }
    public bool IsDeleted { get; set; }

    public VersionRef? Head => Versions.Count == 0 ? null : Versions[^1];

    public long HeadSequence => Head?.Sequence ?? 0;

    public void Apply(DelegateWorkflowRegistered e)
    {
        Id = e.Id;
        Name = e.Name;
        Source = e.Source;
        IsDeleted = false;
    }

    public void Apply(DelegateWorkflowSourceChanged e)
    {
        Source = e.Source;
    }

    public void Apply(DelegateWorkflowVersionRecorded e)
    {
        Name = e.Name;
        Versions.Add(new VersionRef(e.VersionId, e.Sequence, e.CommitSha));
    }

    public void Apply(DelegateWorkflowPublished e)
    {
        PublishedVersionId = e.VersionId;
    }

    public void Apply(DelegateWorkflowDeleted _)
    {
        IsDeleted = true;
    }
}
