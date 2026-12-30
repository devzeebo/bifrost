using Orchestraion.Projects.Events;

namespace Orchestraion.Projects.Aggregate;

public class Project
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsArchived { get; set; }
    public List<Guid> RepositoryIds { get; set; } = [];

    public void Apply(ProjectCreated e)
    {
        Id = e.Id;
        Name = e.Name;
        Description = e.Description;
    }

    public void Apply(ProjectRenamed e)
    {
        Name = e.Name;
    }

    public void Apply(ProjectDescriptionChanged e)
    {
        Description = e.Description;
    }

    public void Apply(ProjectArchived _)
    {
        IsArchived = true;
    }

    public void Apply(ProjectRestored _)
    {
        IsArchived = false;
    }

    public void Apply(RepositoryLinked e)
    {
        if (!RepositoryIds.Contains(e.RepositoryId))
        {
            RepositoryIds.Add(e.RepositoryId);
        }
    }

    public void Apply(RepositoryUnlinked e)
    {
        RepositoryIds.Remove(e.RepositoryId);
    }

    public bool HasRepository(Guid repositoryId) => RepositoryIds.Contains(repositoryId);
}
