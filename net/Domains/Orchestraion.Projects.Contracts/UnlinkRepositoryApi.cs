using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class UnlinkRepositoryApi
{
    /// <summary>Removes a repository link from a project. Unlinking a repository that is not linked is a no-op.</summary>
    public sealed record Command
    {
        public required Guid ProjectId { get; init; }
        public required Guid RepositoryId { get; init; }
    }
}
