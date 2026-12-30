using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class RemoveRepositoryApi
{
    /// <summary>Removes a repository. Rejected while any project still links it.</summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
