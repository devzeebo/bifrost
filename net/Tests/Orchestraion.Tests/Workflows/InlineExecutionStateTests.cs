extern alias Workflows;

using System.Text.Json.Nodes;
using Orchestraion.Workflows.Contracts;
using Shouldly;
using InlineExecutionState = Workflows::Orchestraion.Workflows.Execution.InlineExecutionState;

namespace Orchestraion.Tests.Workflows;

public class InlineExecutionStateTests
{
    [Fact]
    public void round_trips_generation_attempts_and_concluded_ports()
    {
        var portId = Guid.NewGuid();
        var retryId = Guid.NewGuid();
        var gateId = Guid.NewGuid();
        var state = new InlineExecutionState();
        state.BumpGeneration();
        state.RetryAttempts[retryId] = 2;
        state.SetConcluded(portId, JsonValue.Create("plan"));
        state.WaitingGateIds.Add(gateId);

        var metadata = new JsonObject
        {
            [InlineNodeDefaults.MetadataInlineStateKey] = state.ToJson(),
        };

        var read = InlineExecutionState.Read(metadata);
        read.Generation.ShouldBe(1);
        read.RetryAttempts[retryId].ShouldBe(2);
        read.ConcludedPorts[portId]!.GetValue<string>().ShouldBe("plan");
        read.WaitingGateIds.ShouldContain(gateId);
    }
}
