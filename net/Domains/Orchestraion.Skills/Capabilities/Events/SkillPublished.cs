namespace Orchestraion.Capabilities.Events;

/// <summary>
/// Marks a recorded skill version as the one harness nodes run when they reference
/// the capability without pinning a version.
/// </summary>
public sealed record SkillPublished
{
    public required Guid VersionId { get; init; }
}
