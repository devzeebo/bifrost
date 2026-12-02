extern alias Workflows;

using System.Text.Json.Nodes;
using Bifrost.Workflows.Contracts;
using Shouldly;
using WorkflowGraphValidation = Workflows::Bifrost.Workflows.ValueObjects.WorkflowGraphValidation;

namespace Bifrost.Tests.Workflows;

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
                    ["image"] = "bifrost/node",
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
                    ["image"] = "bifrost/node",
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
                    ["image"] = "bifrost/node",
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
}
