namespace Orchestraion.Secrets.Events;

public sealed record SecretDeleted
{
    public required string Name { get; init; }
    public Guid? ProjectId { get; init; }
}
