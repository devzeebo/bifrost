using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class RestoreProjectApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
