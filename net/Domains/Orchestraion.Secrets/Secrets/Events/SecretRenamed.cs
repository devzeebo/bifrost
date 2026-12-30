namespace Orchestraion.Secrets.Events;

public sealed record SecretRenamed
{
    public required string Name { get; init; }
    public required string PreviousName { get; init; }
    public Guid? ProjectId { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
}
