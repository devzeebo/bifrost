extern alias DelegateWorkflow;

using System.Text.Json.Nodes;
using Orchestraion.DelegateWorkflow.Contracts;
using Orchestraion.Workflows.Git;
using Shouldly;
using Codec = DelegateWorkflow::Orchestraion.DelegateWorkflow.Content.DelegateWorkflowDirectoryCodec;
using GraphValidation = DelegateWorkflow::Orchestraion.DelegateWorkflow.ValueObjects.DelegateWorkflowGraphValidation;

namespace Orchestraion.Tests.DelegateWorkflows;

public class DelegateWorkflowDirectoryCodecTests
{
    const string InputTransformer = "export function handler({ input }) {\n  return { data: input.data }\n}\n";
    const string OutputTransformer = "export function handler({ output, workspace }) {\n  return { data: output, workspace }\n}\n";

    [Fact]
    public void write_then_read_round_trips_the_graph()
    {
        var (nodes, connections, review) = Graph();

        var files = Codec.Write("review loop", nodes, connections);
        var content = Codec.Read(files);

        content.Name.ShouldBe("review loop");
        content.Connections.ShouldBe(connections);
        var read = content.Nodes.Single(n => n.Id == review.Id);
        read.Name.ShouldBe("review");
        DelegateNodeDefaults.ReadWorkflowId(read).ShouldBe(DelegateNodeDefaults.ReadWorkflowId(review));
        DelegateNodeDefaults.ReadDescription(read).ShouldBe("Reviews the change");
        DelegateNodeDefaults.ReadInputTransformer(read, review.Inputs[0].Id).ShouldBe(InputTransformer);
        DelegateNodeDefaults.ReadOutputTransformer(read).ShouldBe(OutputTransformer);
    }

    [Fact]
    public void transformers_are_written_as_mjs_files()
    {
        var (nodes, connections, review) = Graph();

        var files = Codec.Write("review loop", nodes, connections);

        var byPath = files.ToDictionary(f => f.Path);
        byPath[$"nodes/{review.Id}/inputs/{review.Inputs[0].Id:D}.mjs"].ReadText().ShouldBe(InputTransformer);
        byPath[$"nodes/{review.Id}/output-transformer.mjs"].ReadText().ShouldBe(OutputTransformer);
        var spec = byPath[$"nodes/{review.Id}/spec.yaml"].ReadText();
        spec.ShouldContain("inputTransformerFiles");
        spec.ShouldNotContain("return { data");
    }

    [Fact]
    public void gate_body_round_trips_through_a_body_mjs_file()
    {
        const string body = "export function handler({ inputs }) {\n  return { ready: false }\n}\n";
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var output = DelegateNodeDefaults.CreateOutputNode();
        var created = DelegateNodeDefaults.CreateGateNode(body);
        var spec = created.Definition!.Spec!.DeepClone().AsObject();
        spec[DelegateNodeDefaults.GatePollIntervalKey] = 60;
        var gate = created with { Definition = created.Definition with { Spec = spec } };
        var normalized = GraphValidation.Validate(
            "gated",
            [entry, gate, output],
            [
                DelegateWorkflowGraphValidationTests.Conn(entry.Outputs[0].Id, gate.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(gate.Outputs[0].Id, output.Inputs[0].Id),
            ]
        );

        var files = Codec.Write("gated", normalized.Nodes, normalized.Connections);
        var content = Codec.Read(files);

        var byPath = files.ToDictionary(f => f.Path);
        byPath[$"nodes/{gate.Id}/body.mjs"].ReadText().ShouldBe(body);
        byPath[$"nodes/{gate.Id}/spec.yaml"].ReadText().ShouldContain(Codec.GateBodyFileKey);
        var read = content.Nodes.Single(n => n.Id == gate.Id);
        DelegateNodeDefaults.IsGate(read).ShouldBeTrue();
        DelegateNodeDefaults.ReadGateBody(read).ShouldBe(body);
        DelegateNodeDefaults.ReadGatePollInterval(read).ShouldBe(TimeSpan.FromSeconds(60));
        Should.NotThrow(() => GraphValidation.Validate("gated", content.Nodes, content.Connections));
    }

    [Fact]
    public void read_rejects_a_missing_transformer_file()
    {
        var (nodes, connections, review) = Graph();
        var files = Codec
            .Write("review loop", nodes, connections)
            .Where(f => !f.Path.EndsWith("output-transformer.mjs", StringComparison.Ordinal))
            .ToList();

        var ex = Should.Throw<Exception>(() => Codec.Read(files));
        ex.GetType().Name.ShouldBe("CommandValidationException");
        ex.Message.ShouldContain("missing transformer file");
    }

    [Fact]
    public void read_rejects_a_directory_without_the_root_file()
    {
        var ex = Should.Throw<Exception>(() => Codec.Read([GitFile.Text("other.yaml", "name: x")]));
        ex.Message.ShouldContain(Codec.DelegateWorkflowFile);
    }

    static (
        IReadOnlyList<DelegateWorkflowNode> Nodes,
        IReadOnlyList<DelegateWorkflowConnection> Connections,
        DelegateWorkflowNode Review
    ) Graph()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode(inputSchema: "{ pr: number }");
        var output = DelegateNodeDefaults.CreateOutputNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(Guid.NewGuid(), "review");
        var spec = review.Definition!.Spec!.DeepClone().AsObject();
        spec[DelegateNodeDefaults.DescriptionKey] = "Reviews the change";
        spec[DelegateNodeDefaults.InputTransformersKey] = new JsonObject
        {
            [review.Inputs[0].Id.ToString("D")] = InputTransformer,
        };
        spec[DelegateNodeDefaults.OutputTransformerKey] = OutputTransformer;
        review = review with { Definition = review.Definition with { Spec = spec } };

        var normalized = GraphValidation.Validate(
            "review loop",
            [entry, review, output],
            [
                DelegateWorkflowGraphValidationTests.Conn(entry.Outputs[0].Id, review.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(review.Outputs[0].Id, output.Inputs[0].Id),
            ]
        );
        return (normalized.Nodes, normalized.Connections, normalized.Nodes.Single(n => n.Id == review.Id));
    }
}
