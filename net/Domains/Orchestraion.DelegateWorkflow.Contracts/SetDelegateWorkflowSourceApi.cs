using Orchestraion.MessageBus;

namespace Orchestraion.DelegateWorkflow.Contracts;

[BusAddress("delegate-workflows")]
public static class SetDelegateWorkflowSourceApi
{
    /// <summary>Repoints at a different repository, subpath, or ref; records its newest commit.</summary>
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required DelegateWorkflowSourceRef Source { get; init; }
    }
}
