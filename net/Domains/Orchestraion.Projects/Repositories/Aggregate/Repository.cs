using Orchestraion.Repositories.Events;

namespace Orchestraion.Repositories.Aggregate;

public class Repository
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string DefaultBranch { get; set; } = "";
    public bool IsRemoved { get; set; }

    public void Apply(RepositoryRegistered e)
    {
        Id = e.Id;
        Name = e.Name;
        Url = e.Url;
        DefaultBranch = e.DefaultBranch;
        IsRemoved = false;
    }

    public void Apply(RepositoryUpdated e)
    {
        Name = e.Name;
        Url = e.Url;
        DefaultBranch = e.DefaultBranch;
    }

    public void Apply(RepositoryRemoved _)
    {
        IsRemoved = true;
    }
}
