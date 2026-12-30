namespace Orchestraion.Repositories.Events;

public sealed record RepositoryRemoved
{
    public required Guid Id { get; init; }
    public required string Url { get; init; }
}
