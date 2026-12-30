namespace Orchestraion.Repositories.Events;

public sealed record RepositoryUpdated
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Url { get; init; }
    public required string PreviousUrl { get; init; }
    public required string DefaultBranch { get; init; }
}
