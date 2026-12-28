namespace Bifrost.TrackedWorkItems.Events;

public sealed record TrackedWorkItemDescribed
{
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
}
