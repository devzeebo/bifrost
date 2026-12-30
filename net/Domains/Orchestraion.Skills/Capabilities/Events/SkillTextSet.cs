namespace Orchestraion.Capabilities.Events;

public sealed record SkillTextSet
{
    public required string Markdown { get; init; }
    public required Guid DerivedAgainstCapabilityVersionId { get; init; }
}
