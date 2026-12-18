extern alias DelegateWorkflow;

using System.Text.Json.Nodes;
using Bifrost.DelegateWorkflow.Contracts;
using Shouldly;
using GraphValidation = DelegateWorkflow::Bifrost.DelegateWorkflow.ValueObjects.DelegateWorkflowGraphValidation;
using SubWorkflowShape = DelegateWorkflow::Bifrost.DelegateWorkflow.ValueObjects.SubWorkflowShape;

namespace Bifrost.Tests.DelegateWorkflows;

public class DelegateWorkflowGraphValidationTests
{
    static readonly Guid ReviewWorkflowId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    static readonly Guid FixWorkflowId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");

    [Fact]
    public void seeds_work_item_input_and_output_when_empty()
    {
        var result = GraphValidation.Validate("empty", []);

        result.Nodes.Count(DelegateNodeDefaults.IsWorkItemInput).ShouldBe(1);
        result.Nodes.Count(DelegateNodeDefaults.IsOutput).ShouldBe(1);
    }

    [Fact]
    public void rejects_styles_other_than_input_execute_and_output()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var output = DelegateNodeDefaults.CreateOutputNode();
        var script = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "script") with
        {
            Definition = new DelegateNodeDefinition { Style = "script", Spec = new JsonObject() },
        };

        var ex = ShouldRejectAsInvalid(() => GraphValidation.Validate("bad", [entry, output, script]));
        ex.Message.ShouldContain("allow only");
    }

    [Fact]
    public void requires_exactly_one_output_node()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();

        var ex = ShouldRejectAsInvalid(() => GraphValidation.Validate("no output", [entry]));
        ex.Message.ShouldContain("exactly one output node");
    }

    [Fact]
    public void execute_node_requires_a_workflow_id()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var output = DelegateNodeDefaults.CreateOutputNode();
        var execute = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review") with
        {
            Definition = new DelegateNodeDefinition
            {
                Style = DelegateNodeStyle.ExecuteWorkflow,
                Spec = new JsonObject(),
            },
        };

        var ex = ShouldRejectAsInvalid(() => GraphValidation.Validate("bad", [entry, output, execute]));
        ex.Message.ShouldContain("workflowId");
    }

    [Fact]
    public void allows_cycles_and_keeps_a_spare_input_on_each_node()
    {
        var graph = ReviewLoop();

        var result = GraphValidation.Validate("loop", graph.Nodes, graph.Connections);

        var connected = result.Connections.Select(c => c.InputPortId).ToHashSet();
        foreach (var node in result.Nodes.Where(n => !DelegateNodeDefaults.IsWorkItemInput(n)))
        {
            node.Inputs.Count(p => !connected.Contains(p.Id)).ShouldBe(1, node.Name);
        }

        result.Nodes.Single(n => n.Id == graph.Review.Id).Inputs.Count.ShouldBe(3);
    }

    [Fact]
    public void allows_an_execute_node_to_loop_back_to_itself()
    {
        var graph = SelfLoop();

        var result = GraphValidation.Validate("self loop", graph.Nodes, graph.Connections);

        result.Connections.ShouldContain(c =>
            c.OutputPortId == graph.Review.Outputs[0].Id && c.InputPortId == graph.Review.Inputs[1].Id
        );
        var review = result.Nodes.Single(n => n.Id == graph.Review.Id);
        review.Inputs.Count.ShouldBe(3);
        review.Inputs[1].Schema.ShouldBe(review.Outputs[0].Schema);
    }

    [Fact]
    public void connected_inputs_inherit_their_feeder_type()
    {
        var graph = ReviewLoop();

        var result = GraphValidation.Validate("loop", graph.Nodes, graph.Connections);

        var review = result.Nodes.Single(n => n.Id == graph.Review.Id);
        review.Inputs[0].Schema.ShouldBe(result.Nodes.Single(DelegateNodeDefaults.IsWorkItemInput).Outputs[0].Schema);
        review.Inputs.Last().Schema.ShouldBe(DelegateNodeDefaults.UnknownSchema);
    }

    [Fact]
    public void execute_output_inherits_the_sub_workflow_output_without_a_transformer()
    {
        var graph = ReviewLoop();

        var result = GraphValidation.Validate("loop", graph.Nodes, graph.Connections, Shapes());

        result.Nodes.Single(n => n.Id == graph.Review.Id).Outputs[0].Schema.ShouldContain("approved");
        result.Nodes.Single(DelegateNodeDefaults.IsOutput).Inputs[0].Schema.ShouldContain("approved");
    }

    [Fact]
    public void rejects_a_missing_sub_workflow()
    {
        var graph = ReviewLoop();
        var shapes = new Dictionary<Guid, SubWorkflowShape>
        {
            [ReviewWorkflowId] = Shapes()[ReviewWorkflowId],
        };

        var ex = ShouldRejectAsInvalid(() =>
            GraphValidation.Validate("loop", graph.Nodes, graph.Connections, shapes)
        );
        ex.Message.ShouldContain("does not exist");
    }

    [Fact]
    public void rejects_two_branches_to_the_same_workflow()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var output = DelegateNodeDefaults.CreateOutputNode();
        var first = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review a");
        var second = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review b");

        var ex = ShouldRejectAsInvalid(() =>
            GraphValidation.Validate(
                "ambiguous",
                [entry, output, first, second],
                [Conn(entry.Outputs[0].Id, first.Inputs[0].Id), Conn(entry.Outputs[0].Id, second.Inputs[0].Id)]
            )
        );
        ex.Message.ShouldContain("distinct workflow");
    }

    [Fact]
    public void input_without_a_transformer_must_already_be_the_work_item()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode(inputSchema: "{ pr: number }");
        var output = DelegateNodeDefaults.CreateOutputNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review");
        var shapes = new Dictionary<Guid, SubWorkflowShape>
        {
            [ReviewWorkflowId] = new(ReviewWorkflowId, "Review", "{ title: string }", "unknown"),
        };

        var ex = ShouldRejectAsInvalid(() =>
            GraphValidation.Validate(
                "mismatch",
                [entry, output, review],
                [Conn(entry.Outputs[0].Id, review.Inputs[0].Id)],
                shapes
            )
        );
        ex.Message.ShouldContain("no input transformer");
    }

    [Fact]
    public void an_input_transformer_lifts_the_work_item_type_check()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode(inputSchema: "{ pr: number }");
        var output = DelegateNodeDefaults.CreateOutputNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review");
        review = WithSpec(review, spec =>
            spec[DelegateNodeDefaults.InputTransformersKey] = new JsonObject
            {
                [review.Inputs[0].Id.ToString("D")] = "export function handler({ input }) { return { data: { title: 'x' } } }",
            }
        );
        var shapes = new Dictionary<Guid, SubWorkflowShape>
        {
            [ReviewWorkflowId] = new(ReviewWorkflowId, "Review", "{ title: string }", "unknown"),
        };

        var result = GraphValidation.Validate(
            "transformed",
            [entry, output, review],
            [Conn(entry.Outputs[0].Id, review.Inputs[0].Id)],
            shapes
        );

        DelegateNodeDefaults
            .ReadInputTransformer(result.Nodes.Single(n => n.Id == review.Id), review.Inputs[0].Id)
            .ShouldNotBeNull();
    }

    [Fact]
    public void drops_transformers_for_unknown_ports_and_blank_bodies()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var output = DelegateNodeDefaults.CreateOutputNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review");
        review = WithSpec(review, spec =>
        {
            spec[DelegateNodeDefaults.InputTransformersKey] = new JsonObject
            {
                [Guid.NewGuid().ToString("D")] = "export function handler() {}",
                [review.Inputs[0].Id.ToString("D")] = "   ",
            };
            spec[DelegateNodeDefaults.OutputTransformerKey] = "";
        });

        var result = GraphValidation.Validate("clean", [entry, output, review]);

        var spec = result.Nodes.Single(n => n.Id == review.Id).Definition!.Spec!.AsObject();
        spec.ContainsKey(DelegateNodeDefaults.InputTransformersKey).ShouldBeFalse();
        spec.ContainsKey(DelegateNodeDefaults.OutputTransformerKey).ShouldBeFalse();
    }

    [Fact]
    public void connected_input_union_parenthesizes_distinct_types()
    {
        var node = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review") with
        {
            Inputs =
            [
                new DelegateWorkflowPort { Id = Guid.NewGuid(), Name = "in", Schema = "{ a: string }" },
                new DelegateWorkflowPort { Id = Guid.NewGuid(), Name = "in2", Schema = "{ b: number }" },
                new DelegateWorkflowPort { Id = Guid.NewGuid(), Name = "in3", Schema = "unknown" },
            ],
        };

        var union = GraphValidation.ConnectedInputUnion(
            node,
            [Conn(Guid.NewGuid(), node.Inputs[0].Id), Conn(Guid.NewGuid(), node.Inputs[1].Id)]
        );

        union.ShouldBe("({ a: string }) | ({ b: number })");
    }

    internal sealed record Loop(
        IReadOnlyList<DelegateWorkflowNode> Nodes,
        IReadOnlyList<DelegateWorkflowConnection> Connections,
        DelegateWorkflowNode Review,
        DelegateWorkflowNode Fix
    );

    /// <summary>entry → review; review → fix | output; fix → review (cycle).</summary>
    internal static Loop ReviewLoop()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode(inputSchema: "{ pr: number }");
        var output = DelegateNodeDefaults.CreateOutputNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review") with
        {
            Inputs =
            [
                new DelegateWorkflowPort { Id = Guid.NewGuid(), Name = "in", Schema = "unknown" },
                new DelegateWorkflowPort { Id = Guid.NewGuid(), Name = "in2", Schema = "unknown" },
            ],
        };
        var fix = DelegateNodeDefaults.CreateExecuteWorkflowNode(FixWorkflowId, "fix");
        return new Loop(
            [entry, review, fix, output],
            [
                Conn(entry.Outputs[0].Id, review.Inputs[0].Id),
                Conn(review.Outputs[0].Id, fix.Inputs[0].Id),
                Conn(review.Outputs[0].Id, output.Inputs[0].Id),
                Conn(fix.Outputs[0].Id, review.Inputs[1].Id),
            ],
            review,
            fix
        );
    }

    /// <summary>entry → review; review → review (self loop) | output.</summary>
    internal static Loop SelfLoop()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var output = DelegateNodeDefaults.CreateOutputNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review") with
        {
            Inputs =
            [
                new DelegateWorkflowPort { Id = Guid.NewGuid(), Name = "in", Schema = "unknown" },
                new DelegateWorkflowPort { Id = Guid.NewGuid(), Name = "in2", Schema = "unknown" },
            ],
        };
        return new Loop(
            [entry, review, output],
            [
                Conn(entry.Outputs[0].Id, review.Inputs[0].Id),
                Conn(review.Outputs[0].Id, review.Inputs[1].Id),
                Conn(review.Outputs[0].Id, output.Inputs[0].Id),
            ],
            review,
            review
        );
    }

    static Dictionary<Guid, SubWorkflowShape> Shapes() =>
        new()
        {
            [ReviewWorkflowId] = new(
                ReviewWorkflowId,
                "Review",
                "unknown",
                "{ data: { approved: boolean }; workspace?: string }"
            ),
            [FixWorkflowId] = new(
                FixWorkflowId,
                "Fix",
                "unknown",
                "{ data: unknown; workspace?: string }"
            ),
        };

    static DelegateWorkflowNode WithSpec(DelegateWorkflowNode node, Action<JsonObject> edit)
    {
        var spec = node.Definition!.Spec!.DeepClone().AsObject();
        edit(spec);
        return node with { Definition = node.Definition with { Spec = spec } };
    }

    internal static DelegateWorkflowConnection Conn(Guid outputPortId, Guid inputPortId) =>
        new()
        {
            Id = Guid.NewGuid(),
            OutputPortId = outputPortId,
            InputPortId = inputPortId,
        };

    // The delegate workflow assembly is aliased, so assert on the exception's name instead of its type.
    static Exception ShouldRejectAsInvalid(Action action)
    {
        var ex = Should.Throw<Exception>(action);
        ex.GetType().Name.ShouldBe("CommandValidationException");
        return ex;
    }
}
