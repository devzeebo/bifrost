using Bifrost.MessageBus;

namespace Bifrost.Projects.Contracts;

[BusAddress("projects")]
public static class CreateProjectApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public string Description { get; init; } = "";
    }
}
