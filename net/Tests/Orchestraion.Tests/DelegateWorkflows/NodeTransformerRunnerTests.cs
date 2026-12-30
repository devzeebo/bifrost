extern alias DelegateWorkflow;

using System.Text.Json.Nodes;
using Shouldly;
using NodeTransformerRunner = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.NodeTransformerRunner;

namespace Orchestraion.Tests.DelegateWorkflows;

public class NodeTransformerRunnerTests
{
    [Fact]
    public async Task input_transformer_receives_input_and_port_name()
    {
        var runner = new NodeTransformerRunner();

        var result = await runner.RunInputTransformer(
            """
            export function handler({ input, portName }) {
              return { data: { title: input.data.title, via: portName }, workspace: input.workspace };
            }
            """,
            new JsonObject { ["data"] = new JsonObject { ["title"] = "fix" }, ["workspace"] = "ws/1" },
            "in2"
        );

        result.Error.ShouldBeNull();
        result.Value!["data"]!["title"]!.GetValue<string>().ShouldBe("fix");
        result.Value["data"]!["via"]!.GetValue<string>().ShouldBe("in2");
        result.Value["workspace"]!.GetValue<string>().ShouldBe("ws/1");
    }

    [Fact]
    public async Task output_transformer_receives_output_input_and_workspace()
    {
        var runner = new NodeTransformerRunner();

        var result = await runner.RunOutputTransformer(
            """
            export default async function ({ output, input, portName, workspace }) {
              return { data: { approved: output.approved, pr: input.data.pr, portName }, workspace };
            }
            """,
            new JsonObject { ["approved"] = true },
            new JsonObject { ["data"] = new JsonObject { ["pr"] = 7 } },
            "in",
            "ws/shared"
        );

        result.Error.ShouldBeNull();
        result.Value!["data"]!["approved"]!.GetValue<bool>().ShouldBeTrue();
        result.Value["data"]!["pr"]!.GetValue<int>().ShouldBe(7);
        result.Value["data"]!["portName"]!.GetValue<string>().ShouldBe("in");
        result.Value["workspace"]!.GetValue<string>().ShouldBe("ws/shared");
    }

    [Fact]
    public async Task a_throwing_transformer_reports_its_error()
    {
        var runner = new NodeTransformerRunner();

        var result = await runner.RunInputTransformer(
            "export function handler() { throw new Error('bad input') }",
            null,
            "in"
        );

        result.Succeeded.ShouldBeFalse();
        var error = result.Error.ShouldNotBeNull();
        error.ShouldContain("input transformer failed");
        error.ShouldContain("bad input");
    }

    [Fact]
    public async Task a_body_without_a_handler_is_rejected()
    {
        var runner = new NodeTransformerRunner();

        var result = await runner.RunInputTransformer("export const value = 1", null, "in");

        result.Succeeded.ShouldBeFalse();
        result.Error!.ShouldContain("must export handler");
    }

    [Fact]
    public async Task a_slow_transformer_times_out()
    {
        var runner = new NodeTransformerRunner(timeout: TimeSpan.FromMilliseconds(300));

        var result = await runner.RunInputTransformer(
            "export async function handler() { await new Promise(r => setTimeout(r, 5000)) }",
            null,
            "in"
        );

        result.Succeeded.ShouldBeFalse();
        result.Error!.ShouldContain("timed out");
    }
}
