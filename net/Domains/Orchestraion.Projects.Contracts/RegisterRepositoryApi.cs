using Orchestraion.MessageBus;

namespace Orchestraion.Projects.Contracts;

[BusAddress("projects")]
public static class RegisterRepositoryApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public required string Url { get; init; }
        public string DefaultBranch { get; init; } = "main";
    }
}
