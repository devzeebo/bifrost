using Orchestraion.Orchestrator.Contracts;

namespace Orchestraion.WorkerNode;

public sealed class NullExecutionLogBroker : IExecutionLogBroker
{
    public void RegisterRun(Guid runId, Guid workItemId, ExecutionLogPaths paths) { }

    public void CompleteRun(Guid runId) { }

    public Task Subscribe(SubscribeRunExecutionLogApi.Command command) => Task.CompletedTask;

    public Task Unsubscribe(UnsubscribeRunExecutionLogApi.Command command) => Task.CompletedTask;
}
