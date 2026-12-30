extern alias Workflows;

using System.Text.Json.Nodes;
using Orchestraion.Workflows.Contracts;
using Shouldly;
using WorkflowGraphValidation = Workflows::Orchestraion.Workflows.ValueObjects.WorkflowGraphValidation;

namespace Orchestraion.Tests.Workflows;

public class WorkflowGraphValidationTests
{
    [Fact]
    public void rejects_duplicate_output_port_names_on_a_node()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var node = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "script-node",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "in",
                    Schema = "unknown",
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "out",
                    Schema = "unknown",
                },
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = " out ",
                    Schema = "unknown",
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Script,
                Spec = new JsonObject
                {
                    ["image"] = "orchestraion/node",
                    ["body"] = "export default async () => ({})",
                },
            },
        };

        var ex = Should.Throw<Exception>(() =>
            WorkflowGraphValidation.Validate("demo", [input, node])
        );
        ex.Message.ShouldContain("duplicate output port name 'out'");
    }

    [Fact]
    public void rejects_duplicate_input_port_names_on_a_node()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var node = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "script-node",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "in",
                    Schema = "unknown",
                },
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "in",
                    Schema = "unknown",
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "out",
                    Schema = "unknown",
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Script,
                Spec = new JsonObject
                {
                    ["image"] = "orchestraion/node",
                    ["body"] = "export default async () => ({})",
                },
            },
        };

        var ex = Should.Throw<Exception>(() =>
            WorkflowGraphValidation.Validate("demo", [input, node])
        );
        ex.Message.ShouldContain("duplicate input port name 'in'");
    }

    [Fact]
    public void allows_same_name_across_input_and_output()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var node = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "script-node",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "data",
                    Schema = "unknown",
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "data",
                    Schema = "unknown",
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Script,
                Spec = new JsonObject
                {
                    ["image"] = "orchestraion/node",
                    ["body"] = "export default async () => ({})",
                },
            },
        };

        var result = WorkflowGraphValidation.Validate(
            "demo",
            [input, node],
            [
                new WorkflowConnection
                {
                    Id = Guid.NewGuid(),
                    OutputPortId = input.Outputs[0].Id,
                    InputPortId = node.Inputs[0].Id,
                },
            ]
        );
        result.Nodes.ShouldContain(n => n.Id == node.Id);
    }

    [Fact]
    public void rejects_cycles_without_retry()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var aIn = Guid.NewGuid();
        var aLoopIn = Guid.NewGuid();
        var aOut = Guid.NewGuid();
        var bIn = Guid.NewGuid();
        var bOut = Guid.NewGuid();
        var a = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "a",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = aIn,
                    Name = "in",
                    Schema = "unknown",
                },
                new WorkflowPort
                {
                    Id = aLoopIn,
                    Name = "loop",
                    Schema = "unknown",
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = aOut,
                    Name = "out",
                    Schema = "unknown",
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Script,
                Spec = new JsonObject
                {
                    ["image"] = "orchestraion/node",
                    ["body"] = "export default async () => ({})",
                },
            },
        };
        var b = ScriptNode("b", bIn, bOut);

        var ex = Should.Throw<Exception>(() =>
            WorkflowGraphValidation.Validate(
                "cycle",
                [input, a, b],
                [
                    Conn(input.Outputs[0].Id, aIn),
                    Conn(aOut, bIn),
                    Conn(bOut, aLoopIn),
                ]
            )
        );
        ex.Message.ShouldContain("cycle");
        ex.Message.ShouldContain("retry");
    }

    [Fact]
    public void allows_cycles_that_pass_through_retry()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var retry = RetryNode();
        var planIn = Guid.NewGuid();
        var planOut = Guid.NewGuid();
        var gateIn = Guid.NewGuid();
        var gateApprove = Guid.NewGuid();
        var gateRework = Guid.NewGuid();
        var plan = ScriptNode("plan", planIn, planOut);
        var gate = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "gate",
            Position = new NodePosition { X = 400, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = gateIn,
                    Name = "in",
                    Schema = "unknown",
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = gateApprove,
                    Name = "approved",
                    Schema = "unknown",
                },
                new WorkflowPort
                {
                    Id = gateRework,
                    Name = "rework",
                    Schema = "unknown",
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Gate,
                Spec = new JsonObject
                {
                    ["body"] = "export async function handler() { return { ready: true }; }",
                },
            },
        };

        var result = WorkflowGraphValidation.Validate(
            "loop",
            [input, retry, plan, gate],
            [
                Conn(input.Outputs[0].Id, retry.Inputs.Single(p => p.Name == "input").Id),
                Conn(gateRework, retry.Inputs.Single(p => p.Name == "retry").Id),
                Conn(retry.Outputs[0].Id, planIn),
                Conn(planOut, gateIn),
            ]
        );

        result.Nodes.Single(n => n.Id == gate.Id).Inputs.Count.ShouldBe(2);
        result.Nodes.ShouldContain(n => InlineNodeDefaults.IsRetry(n));
    }

    [Fact]
    public void retry_requires_max_retries()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var retry = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "retry",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "input",
                    Schema = "unknown",
                },
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "retry",
                    Schema = "unknown",
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "out",
                    Schema = "unknown",
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Retry,
                Spec = new JsonObject(),
            },
        };

        var ex = Should.Throw<Exception>(() =>
            WorkflowGraphValidation.Validate("bad-retry", [input, retry])
        );
        ex.Message.ShouldContain("maxRetries");
    }

    const string DocumentedGoal = "/** Work item goal payload */object";
    const string DocumentedPlan = "/** Implementation plan markdown */string";
    const string DocumentedPrompt = "/** Approved plan to implement */string";
    const string DocumentedResult = "/** Summary of changes made */string";

    [Fact]
    public void rejects_invalid_harness_tool_profile()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var node = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "plan",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "goal",
                    Schema = DocumentedGoal,
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "plan",
                    Schema = DocumentedPlan,
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Harness,
                Spec = new JsonObject { ["toolProfile"] = "browse" },
            },
        };

        var ex = Should.Throw<Exception>(() =>
            WorkflowGraphValidation.Validate("demo", [input, node])
        );
        ex.Message.ShouldContain("toolProfile must be \"plan\", \"implement\", or \"review\"");
    }

    [Fact]
    public void accepts_review_harness_tool_profile()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var node = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "review",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "goal",
                    Schema = DocumentedGoal,
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "plan",
                    Schema = DocumentedPlan,
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Harness,
                Spec = new JsonObject { ["toolProfile"] = "review" },
            },
        };

        var result = WorkflowGraphValidation.Validate("demo", [input, node]);
        result.Nodes.ShouldContain(item =>
            item.Name == "review"
            && item.Definition != null
            && item.Definition.Spec != null
            && item.Definition.Spec["toolProfile"]!.GetValue<string>() == "review"
        );
    }

    [Fact]
    public void rejects_harness_ports_without_jsdoc()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var node = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "plan",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "goal",
                    Schema = "string",
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "plan",
                    Schema = DocumentedPlan,
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Harness,
                Spec = new JsonObject { ["toolProfile"] = "plan" },
            },
        };

        var ex = Should.Throw<Exception>(() =>
            WorkflowGraphValidation.Validate("demo", [input, node])
        );
        ex.Message.ShouldContain("requires JSDoc");
    }

    [Fact]
    public void rejects_harness_output_unknown()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var node = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "plan",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "goal",
                    Schema = DocumentedGoal,
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "plan",
                    Schema = "/** anything */unknown",
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Harness,
                Spec = new JsonObject { ["toolProfile"] = "plan" },
            },
        };

        var ex = Should.Throw<Exception>(() =>
            WorkflowGraphValidation.Validate("demo", [input, node])
        );
        ex.Message.ShouldContain("strict concrete type");
    }

    [Fact]
    public void allows_plan_and_implement_tool_profiles()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var planIn = Guid.NewGuid();
        var planOut = Guid.NewGuid();
        var plan = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "plan",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = planIn,
                    Name = "goal",
                    Schema = DocumentedGoal,
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = planOut,
                    Name = "plan",
                    Schema = DocumentedPlan,
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Harness,
                Spec = new JsonObject { ["toolProfile"] = "plan" },
            },
        };
        var implementIn = Guid.NewGuid();
        var implement = new WorkflowNode
        {
            Id = Guid.NewGuid(),
            Name = "implement",
            Position = new NodePosition { X = 400, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = implementIn,
                    Name = "prompt",
                    Schema = DocumentedPrompt,
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "result",
                    Schema = DocumentedResult,
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Harness,
                Spec = new JsonObject { ["toolProfile"] = "implement" },
            },
        };

        var result = WorkflowGraphValidation.Validate(
            "demo",
            [input, plan, implement],
            [
                Conn(input.Outputs[0].Id, planIn),
                Conn(planOut, implementIn),
            ]
        );
        result.Nodes.ShouldContain(n => n.Id == plan.Id);
        result.Nodes.ShouldContain(n => n.Id == implement.Id);
    }

    [Fact]
    public void empty_workflow_seeds_input_and_output_nodes()
    {
        var result = WorkflowGraphValidation.Validate("empty", []);

        result.Nodes.Count(WorkItemInputDefaults.IsWorkItemInput).ShouldBe(1);
        result.Nodes.Count(WorkflowOutputDefaults.IsWorkflowOutput).ShouldBe(1);
    }

    [Fact]
    public void output_node_inherits_the_type_of_the_port_feeding_it()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var output = WorkflowOutputDefaults.CreateNode();
        var scriptIn = Guid.NewGuid();
        var scriptOut = Guid.NewGuid();
        var script = ScriptNode("build", scriptIn, scriptOut) with
        {
            Outputs = [new WorkflowPort { Id = scriptOut, Name = "out", Schema = "{ ok: boolean }" }],
        };

        var result = WorkflowGraphValidation.Validate(
            "typed",
            [input, script, output],
            [Conn(input.Outputs[0].Id, scriptIn), Conn(scriptOut, output.Inputs[0].Id)]
        );

        result.Nodes.Single(WorkflowOutputDefaults.IsWorkflowOutput).Inputs[0].Schema.ShouldContain("ok");
    }

    [Fact]
    public void unconnected_output_node_is_unknown_even_when_saved_with_a_type()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var output = WorkflowOutputDefaults.CreateNode();
        output = output with { Inputs = [output.Inputs[0] with { Schema = "{ stale: string }" }] };

        var result = WorkflowGraphValidation.Validate("loose", [input, output]);

        result.Nodes.Single(WorkflowOutputDefaults.IsWorkflowOutput).Inputs[0].Schema.ShouldBe(
            WorkflowOutputDefaults.DefaultSchema
        );
    }

    [Fact]
    public void rejects_more_than_one_output_node()
    {
        var input = WorkItemInputDefaults.CreateNode();

        var ex = Should.Throw<Exception>(() =>
            WorkflowGraphValidation.Validate(
                "two outputs",
                [input, WorkflowOutputDefaults.CreateNode(), WorkflowOutputDefaults.CreateNode()]
            )
        );
        ex.Message.ShouldContain("at most one output node");
    }

    [Fact]
    public void rejects_output_node_with_output_ports()
    {
        var input = WorkItemInputDefaults.CreateNode();
        var output = WorkflowOutputDefaults.CreateNode() with
        {
            Outputs = [new WorkflowPort { Id = Guid.NewGuid(), Name = "out", Schema = "unknown" }],
        };

        var ex = Should.Throw<Exception>(() => WorkflowGraphValidation.Validate("bad", [input, output]));
        ex.Message.ShouldContain("cannot have output ports");
    }

    static WorkflowNode ScriptNode(string name, Guid inputId, Guid outputId) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = inputId,
                    Name = "in",
                    Schema = "unknown",
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = outputId,
                    Name = "out",
                    Schema = "unknown",
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Script,
                Spec = new JsonObject
                {
                    ["image"] = "orchestraion/node",
                    ["body"] = "export default async () => ({})",
                },
            },
        };

    static WorkflowNode RetryNode() =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = "retry",
            Position = new NodePosition { X = 200, Y = 40 },
            Inputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "input",
                    Schema = "unknown",
                },
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "retry",
                    Schema = "unknown",
                },
            ],
            Outputs =
            [
                new WorkflowPort
                {
                    Id = Guid.NewGuid(),
                    Name = "out",
                    Schema = "unknown",
                },
            ],
            Definition = new NodeDefinition
            {
                Style = DefinitionStyle.Retry,
                Spec = new JsonObject { ["maxRetries"] = 3 },
            },
        };

    static WorkflowConnection Conn(Guid outputPortId, Guid inputPortId) =>
        new()
        {
            Id = Guid.NewGuid(),
            OutputPortId = outputPortId,
            InputPortId = inputPortId,
        };
}
