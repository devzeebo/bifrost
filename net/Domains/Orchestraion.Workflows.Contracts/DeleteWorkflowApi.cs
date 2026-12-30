using Orchestraion.MessageBus;

namespace Orchestraion.Workflows.Contracts;

[BusAddress("workflows")]
public static class DeleteWorkflowApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
