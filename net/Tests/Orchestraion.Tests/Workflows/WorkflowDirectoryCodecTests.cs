extern alias Workflows;

using System.Text.Json.Nodes;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Git;
using Shouldly;
using Codec = Workflows::Orchestraion.Workflows.Content.WorkflowDirectoryCodec;

namespace Orchestraion.Tests.Workflows;

public class WorkflowDirectoryCodecTests
{
    static (IReadOnlyList<WorkflowNode> Nodes, IReadOnlyList<WorkflowConnection> Connections) Graph()
    {
        var entry = WorkItemInputDefaults.CreateNode(inputSchema: "{ feature: string }");
        var inputId = Guid.NewGuid();
        var script = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "build",
            Position = new NodePosition { X = 12.5, Y = -3 },
            Inputs = [new WorkflowPort { Id = inputId, Name = "in", Schema = "object" }],
            Outputs = [new WorkflowPort { Id = Guid.NewGuid(), Name = "out", Schema = "{ ok: boolean }" }],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Script,
                Spec = new JsonObject
                {
                    ["image"] = "orchestraion/node",
                    ["body"] = "export async function handler(run) {\n  return { ok: true };\n}\n",
                },
            },
        };
        var harness = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "agent",
            Position = new NodePosition { X = 100, Y = 200 },
            Inputs = [],
            Outputs = [],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Harness,
                Spec = new JsonObject
                {
                    ["identity"] = "agent",
                    ["retries"] = 3,
                    ["temperature"] = 0.5,
                    ["enabled"] = true,
                    ["lookalikeBool"] = "true",
                    ["lookalikeNumber"] = "123",
                    ["empty"] = null,
                    ["tags"] = new JsonArray("a", "b: c"),
                    ["nested"] = new JsonObject { ["key"] = "value # not a comment" },
                },
            },
        };
        var connection = new WorkflowConnection
        {
            Id = Guid.NewGuid(),
            OutputPortId = entry.Outputs[0].Id,
            InputPortId = inputId,
        };
        return ([entry, script, harness], [connection]);
    }

    // The workflows assembly is aliased, so assert on the exception's name instead of its type.
    static void ShouldRejectAsInvalid(Action action) =>
        Should.Throw<Exception>(action).GetType().Name.ShouldBe("CommandValidationException");

    [Fact]
    public void write_then_read_round_trips_the_graph()
    {
        var (nodes, connections) = Graph();

        var files = Codec.Write("round trip", nodes, connections);
        var content = Codec.Read(files);

        content.Name.ShouldBe("round trip");
        content.Connections.ShouldBe(connections);
        content.Nodes.Count.ShouldBe(3);
        var script = content.Nodes.Single(n => n.Name == "build");
        script.Position.ShouldBe(new NodePosition { X = 12.5, Y = -3 });
        script.Definition!.Spec!["body"]!.GetValue<string>().ShouldContain("return { ok: true };");
        script.Outputs[0].Schema.ShouldBe("{ok:boolean}");
        var spec = content.Nodes.Single(n => n.Name == "agent").Definition!.Spec!.AsObject();
        spec["retries"]!.GetValue<long>().ShouldBe(3);
        spec["temperature"]!.GetValue<double>().ShouldBe(0.5);
        spec["enabled"]!.GetValue<bool>().ShouldBeTrue();
        spec["lookalikeBool"]!.GetValue<string>().ShouldBe("true");
        spec["lookalikeNumber"]!.GetValue<string>().ShouldBe("123");
        spec["empty"].ShouldBeNull();
        spec["tags"]!.AsArray().Select(x => x!.GetValue<string>()).ShouldBe(["a", "b: c"]);
        spec["nested"]!["key"]!.GetValue<string>().ShouldBe("value # not a comment");
    }

    [Fact]
    public void layout_uses_yaml_files_and_a_separate_script_body()
    {
        var (nodes, connections) = Graph();
        var scriptId = nodes.Single(n => n.Name == "build").Id;

        var files = Codec.Write("layout", nodes, connections).ToDictionary(f => f.Path);

        files.Keys.ShouldContain("workflow.yaml");
        files.Keys.ShouldContain($"nodes/{scriptId}/spec.yaml");
        files.Keys.ShouldContain($"nodes/{scriptId}/body.mjs");
        files[$"nodes/{scriptId}/spec.yaml"].ReadText().ShouldContain("bodyFile: body.mjs");
        files[$"nodes/{scriptId}/spec.yaml"].ReadText().ShouldNotContain("export async");
        files.Values.Where(f => f.Path.EndsWith(".yaml")).ShouldAllBe(f => !f.ReadText().TrimStart().StartsWith('{'));
    }

    [Fact]
    public void output_is_deterministic()
    {
        var (nodes, connections) = Graph();

        var first = Codec.Write("stable", nodes, connections);
        var second = Codec.Write("stable", nodes, connections);

        first.Select(f => (f.Path, f.ReadText())).ShouldBe(second.Select(f => (f.Path, f.ReadText())));
    }

    [Fact]
    public void read_rejects_missing_workflow_file()
    {
        ShouldRejectAsInvalid(() => Codec.Read([GitFile.Text("other.yaml", "a: 1")]));
    }

    [Fact]
    public void read_rejects_invalid_yaml()
    {
        ShouldRejectAsInvalid(
            () => Codec.Read([GitFile.Text("workflow.yaml", "name: [unterminated")])
        );
    }

    [Fact]
    public void read_rejects_missing_spec_file()
    {
        var (nodes, connections) = Graph();
        var files = Codec.Write("broken", nodes, connections)
            .Where(f => !f.Path.EndsWith("spec.yaml"))
            .ToList();

        ShouldRejectAsInvalid(() => Codec.Read(files));
    }

    [Fact]
    public void read_runs_graph_validation()
    {
        var (nodes, connections) = Graph();
        var files = Codec.Write("invalid", nodes, [.. connections, .. connections]).ToList();

        ShouldRejectAsInvalid(() => Codec.Read(files));
    }
}
