using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class ChangeProjectDescriptionApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public string Description { get; init; } = "";
    }
}
