namespace Orchestraion.Projects.Events;

public sealed record RepositoryUnlinked
{
    public required Guid ProjectId { get; init; }
    public required Guid RepositoryId { get; init; }
}
