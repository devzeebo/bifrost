namespace Orchestraion.Secrets.Events;

public sealed record SecretCreated
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public Guid? ProjectId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
