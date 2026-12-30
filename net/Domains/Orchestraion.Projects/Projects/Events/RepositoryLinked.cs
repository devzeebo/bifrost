namespace Orchestraion.Projects.Events;

public sealed record RepositoryLinked
{
    public required Guid ProjectId { get; init; }
    public required Guid RepositoryId { get; init; }
}
