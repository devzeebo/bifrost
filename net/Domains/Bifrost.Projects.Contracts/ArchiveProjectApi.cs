using Bifrost.MessageBus;

namespace Bifrost.Projects.Contracts;

[BusAddress("projects")]
public static class ArchiveProjectApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
