using Orchestraion.MessageBus;

namespace Orchestraion.Orchestrator.Contracts;

/// <summary>
/// Asks the holding worker to start (or keep) streaming live logs for a run.
/// </summary>
[BusAddress("worker")]
public static class SubscribeRunExecutionLogApi
{
    public sealed record Command : INodeAffinity
    {
        public required Guid WorkerId { get; init; }
        public required Guid WorkItemId { get; init; }
        public required Guid RunId { get; init; }
        public required Guid SubscriberId { get; init; }

        public string? Node => WorkerId.ToString("D");
    }
}
