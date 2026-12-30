using Orchestraion.MessageBus;

namespace Orchestraion.Orchestrator.Contracts;

[BusAddress("orchestrator")]
public static class SucceedTrackedWorkItemApi
{
    public sealed record Command : TrackedWorkItemCommand
    {
        public required Guid Id { get; init; }
        public required Guid RunId { get; init; }
    }
}
