extern alias Workflows;

using System.Text.Json.Nodes;
using Shouldly;
using NodeGateScriptRunner = Workflows::Orchestraion.Workflows.Execution.NodeGateScriptRunner;

namespace Orchestraion.Tests.Workflows;

public class NodeGateScriptRunnerTests
{
    [Fact]
    public async Task ready_false_waits()
    {
        var runner = new NodeGateScriptRunner();
        var result = await runner.Run(
            """
            export async function handler() {
              return { ready: false };
            }
            """,
            new JsonObject()
        );

        result.Error.ShouldBeNull();
        result.Ready.ShouldBeFalse();
    }

    [Fact]
    public async Task ready_true_returns_outputs()
    {
        var runner = new NodeGateScriptRunner();
        var result = await runner.Run(
            """
            export async function handler({ inputs }) {
              return { ready: true, outputs: { approved: inputs.plan ?? 'ok' } };
            }
            """,
            new JsonObject { ["plan"] = "do the thing" }
        );

        result.Error.ShouldBeNull();
        result.Ready.ShouldBeTrue();
        result.Outputs!["approved"]!.GetValue<string>().ShouldBe("do the thing");
    }

    [Fact]
    public async Task gate_receives_work_item_and_node_identity()
    {
        var runner = new NodeGateScriptRunner();
        var workItemId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var nodeId = Guid.Parse("11111111-2222-3333-4444-555555555555");

        var result = await runner.Run(
            """
            export async function handler({ workItemId, nodeId }) {
              return { ready: true, outputs: { approved: workItemId + ':' + nodeId } };
            }
            """,
            new JsonObject(),
            workItemId,
            nodeId
        );

        result.Error.ShouldBeNull();
        result.Outputs!["approved"]!.GetValue<string>().ShouldBe($"{workItemId:D}:{nodeId:D}");
    }

    [Fact]
    public async Task gate_can_return_an_arm()
    {
        var runner = new NodeGateScriptRunner();

        var result = await runner.Run(
            """
            export async function handler() {
              return { ready: false, arm: { source: 'github', match: { owner: 'acme', repo: 'widgets', pullNumber: 7 } } };
            }
            """,
            new JsonObject()
        );

        result.Error.ShouldBeNull();
        result.Ready.ShouldBeFalse();
        result.Arm.ShouldNotBeNull();
        result.Arm.Source.ShouldBe("github");
        result.Arm.Match["repo"]!.GetValue<string>().ShouldBe("widgets");
    }
}
