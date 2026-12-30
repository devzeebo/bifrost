extern alias DelegateWorkflow;

using System.Text.Json.Nodes;
using Orchestraion.DelegateWorkflow.Contracts;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Tests.Support;
using Orchestraion.Wake.Contracts;
using Orchestraion.WorkItems.Contracts;
using Shouldly;
using AdvanceDelegateWorkflowExecution = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.AdvanceDelegateWorkflowExecution;
using WakeNodeHandler = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.WakeNodeHandler;

namespace Orchestraion.Tests.DelegateWorkflows;

public class WakeNodeHandlerTests
{
    [Fact]
    public async Task a_wake_advances_the_root_still_waiting_on_that_gate()
    {
        var rootId = Guid.NewGuid();
        var gateId = Guid.NewGuid();
        var bus = new LedgerBus(rootId, Waiting(gateId));
        var (local, recorder) = RecordingMessageBus.Create();

        await WakeNodeHandler.Handle(new WakeNode { WorkItemId = rootId, NodeId = gateId }, bus, local);

        recorder.Published.ShouldHaveSingleItem().ShouldBeOfType<AdvanceDelegateWorkflowExecution>()
            .RootWorkItemId.ShouldBe(rootId);
    }

    [Fact]
    public async Task a_wake_is_ignored_when_the_gate_is_no_longer_waiting()
    {
        var rootId = Guid.NewGuid();
        var gateId = Guid.NewGuid();
        var bus = new LedgerBus(
            rootId,
            new DelegateExecutionState { CurrentNodeId = gateId, ActiveKind = null, ActiveNodeId = null }
        );
        var (local, recorder) = RecordingMessageBus.Create();

        await WakeNodeHandler.Handle(new WakeNode { WorkItemId = rootId, NodeId = gateId }, bus, local);

        recorder.Published.ShouldBeEmpty();
    }

    static DelegateExecutionState Waiting(Guid gateId) =>
        new()
        {
            CurrentNodeId = gateId,
            ActiveNodeId = gateId,
            ActiveKind = DelegateExecutionState.Kinds.Gate,
        };

    sealed class LedgerBus(Guid rootId, DelegateExecutionState state) : IOrchestraionBus
    {
        public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<TResponse> Request<TRequest, TResponse>(
            TRequest request,
            CancellationToken cancellationToken = default
        )
        {
            if (request is GetWorkItemApi.Query query && query.Id == rootId)
            {
                object response = new GetWorkItemApi.Response
                {
                    Id = rootId,
                    Data = new JsonObject(),
                    Status = "open",
                    Metadata = new JsonObject
                    {
                        [DelegateWorkItemDefaults.MetadataDelegateWorkflowIdKey] = Guid.NewGuid().ToString("D"),
                        [DelegateWorkItemDefaults.MetadataDelegateExecutionStateKey] = state.ToJson()!.DeepClone(),
                    },
                    Relationships = [],
                };
                return Task.FromResult((TResponse)response);
            }

            throw new BusException(new BusError { Code = BusErrorCodes.NotFound, Message = "missing" });
        }
    }
}
