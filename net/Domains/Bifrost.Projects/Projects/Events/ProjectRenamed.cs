namespace Bifrost.Projects.Events;

public sealed record ProjectRenamed
{
    public required string Name { get; init; }
}
