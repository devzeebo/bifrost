using Orchestraion.Orchestrator.Contracts;

namespace Orchestraion.WorkerNode;

public sealed record RegisterWorker
{
    public required Guid NodeId { get; init; }
}

public static class RegisterWorkerHandler
{
    public static WorkerNodeRegistered.Command Handle(RegisterWorker command) =>
        new() { Id = command.NodeId };
}
