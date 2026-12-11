extern alias Workflows;

using System.Text.Json.Nodes;
using Shouldly;
using NodeGateScriptRunner = Workflows::Bifrost.Workflows.Execution.NodeGateScriptRunner;

namespace Bifrost.Tests.Workflows;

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
}
