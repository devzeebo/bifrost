using Orchestraion.Secrets.Events;

namespace Orchestraion.Secrets.Aggregate;

public class Secret
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public Guid? ProjectId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }

    public void Apply(SecretCreated e)
    {
        Id = e.Id;
        Name = e.Name;
        ProjectId = e.ProjectId;
        CreatedAt = e.CreatedAt;
        UpdatedAt = e.CreatedAt;
        IsDeleted = false;
    }

    public void Apply(SecretRenamed e)
    {
        Name = e.Name;
        UpdatedAt = e.UpdatedAt;
    }

    public void Apply(SecretValueChanged e)
    {
        UpdatedAt = e.UpdatedAt;
    }

    public void Apply(SecretDeleted _)
    {
        IsDeleted = true;
    }
}
