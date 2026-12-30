extern alias Workflows;

using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Tests.Support;
using Orchestraion.Wake.Contracts;
using Orchestraion.WorkItems.Contracts;
using Orchestraion.Workflows.Contracts;
using Shouldly;
using AdvanceWorkflowExecution = Workflows::Orchestraion.Workflows.Execution.AdvanceWorkflowExecution;
using InlineExecutionState = Workflows::Orchestraion.Workflows.Execution.InlineExecutionState;
using WakeNodeHandler = Workflows::Orchestraion.Workflows.Execution.WakeNodeHandler;

namespace Orchestraion.Tests.Workflows;

public class WorkflowWakeNodeHandlerTests
{
    [Fact]
    public async Task a_wake_advances_the_root_still_waiting_on_that_gate()
    {
        var rootId = Guid.NewGuid();
        var gateId = Guid.NewGuid();
        var state = new InlineExecutionState();
        state.WaitingGateIds.Add(gateId);
        var bus = new LedgerBus(rootId, state);
        var (local, recorder) = RecordingMessageBus.Create();

        await WakeNodeHandler.Handle(new WakeNode { WorkItemId = rootId, NodeId = gateId }, bus, local);

        recorder.Published.ShouldHaveSingleItem().ShouldBeOfType<AdvanceWorkflowExecution>()
            .RootWorkItemId.ShouldBe(rootId);
    }

    [Fact]
    public async Task a_wake_is_ignored_when_the_gate_is_no_longer_waiting()
    {
        var rootId = Guid.NewGuid();
        var gateId = Guid.NewGuid();
        var bus = new LedgerBus(rootId, new InlineExecutionState());
        var (local, recorder) = RecordingMessageBus.Create();

        await WakeNodeHandler.Handle(new WakeNode { WorkItemId = rootId, NodeId = gateId }, bus, local);

        recorder.Published.ShouldBeEmpty();
    }

    sealed class LedgerBus(Guid rootId, InlineExecutionState state) : IOrchestraionBus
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
                        [InlineNodeDefaults.MetadataInlineStateKey] = state.ToJson(),
                    },
                    Relationships = [],
                };
                return Task.FromResult((TResponse)response);
            }

            throw new BusException(new BusError { Code = BusErrorCodes.NotFound, Message = "missing" });
        }
    }
}
