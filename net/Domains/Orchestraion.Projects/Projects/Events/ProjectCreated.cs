namespace Orchestraion.Projects.Events;

public sealed record ProjectCreated
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
}
