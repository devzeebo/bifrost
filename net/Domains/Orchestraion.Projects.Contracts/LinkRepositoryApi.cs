using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class LinkRepositoryApi
{
    /// <summary>Links a registered repository to a project. Linking twice is a no-op.</summary>
    public sealed record Command
    {
        public required Guid ProjectId { get; init; }
        public required Guid RepositoryId { get; init; }
    }
}
