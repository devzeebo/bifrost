extern alias Workflows;

using Orchestraion.Workflows.Contracts;
using Shouldly;
using GateSignals = Workflows::Orchestraion.Workflows.Execution.GateSignals;
using WorkflowSnapshot = Workflows::Orchestraion.Workflows.Execution.WorkflowSnapshot;

namespace Orchestraion.Tests.Workflows;

public class GateSignalsTests
{
    static readonly Guid RootId = Guid.NewGuid();
    static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-12-22T12:00:00Z");

    [Fact]
    public void a_newly_waiting_gate_is_announced_with_its_name()
    {
        var gate = Gate("Approve plan");

        var changes = GateSignals.Diff(RootId, Snapshot(gate), new HashSet<Guid>(), new HashSet<Guid> { gate.Id }, At);

        var stopped = changes.Stopped.ShouldHaveSingleItem();
        stopped.WorkItemId.ShouldBe(RootId);
        stopped.GateNodeId.ShouldBe(gate.Id);
        stopped.GateName.ShouldBe("Approve plan");
        stopped.StoppedAt.ShouldBe(At);
        changes.Cleared.ShouldBeEmpty();
    }

    [Fact]
    public void a_gate_still_waiting_on_a_later_poll_is_not_announced_again()
    {
        var gate = Gate("Approve plan");
        var waiting = new HashSet<Guid> { gate.Id };

        var changes = GateSignals.Diff(RootId, Snapshot(gate), waiting, waiting, At);

        changes.Stopped.ShouldBeEmpty();
        changes.Cleared.ShouldBeEmpty();
    }

    [Fact]
    public void a_gate_that_stops_waiting_is_cleared()
    {
        var gate = Gate("Approve plan");

        var changes = GateSignals.Diff(RootId, Snapshot(gate), new HashSet<Guid> { gate.Id }, new HashSet<Guid>(), At);

        changes.Stopped.ShouldBeEmpty();
        var cleared = changes.Cleared.ShouldHaveSingleItem();
        cleared.WorkItemId.ShouldBe(RootId);
        cleared.GateNodeId.ShouldBe(gate.Id);
    }

    static WorkflowNode Gate(string name) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            Position = new NodePosition { X = 0, Y = 0 },
            Inputs = [],
            Outputs = [],
        };

    static WorkflowSnapshot Snapshot(params WorkflowNode[] nodes) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = "workflow",
            Version = 1,
            Nodes = nodes,
            Connections = [],
        };
}
