using Orchestraion.MessageBus;

namespace Orchestraion.Orchestrator.Contracts;

[BusAddress("orchestrator")]
public static class CancelTrackedWorkItemApi
{
    public sealed record Command : TrackedWorkItemCommand
    {
        public required Guid Id { get; init; }
    }
}
