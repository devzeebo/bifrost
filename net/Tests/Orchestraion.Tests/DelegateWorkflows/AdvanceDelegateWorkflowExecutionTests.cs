extern alias DelegateWorkflow;

using System.Text.Json.Nodes;
using Orchestraion.DelegateWorkflow.Contracts;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Wake.Contracts;
using Orchestraion.Workflows.Contracts;
using Orchestraion.WorkItems.Contracts;
using Microsoft.Extensions.Options;
using Shouldly;
using AdvanceDelegateWorkflowExecution = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.AdvanceDelegateWorkflowExecution;
using AdvanceDelegateWorkflowExecutionHandler = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.AdvanceDelegateWorkflowExecutionHandler;
using DelegateExecutionOptions = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.DelegateExecutionOptions;
using DelegateGateResult = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.DelegateGateResult;
using DelegateWorkflowSnapshot = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.DelegateWorkflowSnapshot;
using IDelegateAdvanceScheduler = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.IDelegateAdvanceScheduler;
using IDelegateGateScriptRunner = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.IDelegateGateScriptRunner;
using IDelegateWorkflowRouter = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.IDelegateWorkflowRouter;
using INodeTransformerRunner = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.INodeTransformerRunner;
using ISubWorkflowCatalog = DelegateWorkflow::Orchestraion.DelegateWorkflow.ValueObjects.ISubWorkflowCatalog;
using RoutingException = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.RoutingException;
using RoutingRequest = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.RoutingRequest;
using SubWorkflowShape = DelegateWorkflow::Orchestraion.DelegateWorkflow.ValueObjects.SubWorkflowShape;
using TransformerResult = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.TransformerResult;

namespace Orchestraion.Tests.DelegateWorkflows;

public class AdvanceDelegateWorkflowExecutionTests
{
    static readonly Guid ReviewWorkflowId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    static readonly Guid FixWorkflowId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");

    [Fact]
    public async Task single_outgoing_edge_runs_the_next_node_without_asking_the_router()
    {
        var run = new Run(Linear());

        await run.Advance();
        run.Bus.Scheduled.Single().WorkflowId.ShouldBe(ReviewWorkflowId);
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Executing);

        await run.CompleteActive(new JsonObject { ["data"] = new JsonObject { ["approved"] = true } });

        run.Router.Requests.ShouldBeEmpty();
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Succeeded);
        WorkflowOutputDefaults.TryReadWorkflowOutput(run.RootMetadata, out var output).ShouldBeTrue();
        output!["data"]!["approved"]!.GetValue<bool>().ShouldBeTrue();
        run.State.Steps.Select(s => s.NodeName).ShouldBe(["review", "Output"]);
        run.State.Steps.All(s => s.Decision is null).ShouldBeTrue();
    }

    [Fact]
    public async Task workspace_and_data_are_forwarded_verbatim_without_a_transformer()
    {
        var run = new Run(Linear(), workspace: "repos/app");

        await run.Advance();

        var scheduled = run.Bus.Scheduled.Single();
        scheduled.Workspace.ShouldBe("repos/app");
        scheduled.Data["pr"]!.GetValue<int>().ShouldBe(1);
        scheduled.ParentWorkItemId.ShouldBe(run.RootId);
    }

    [Fact]
    public async Task input_transformer_produces_the_work_item_including_workspace()
    {
        var graph = Linear();
        var review = graph.Nodes.Single(DelegateNodeDefaults.IsExecuteWorkflow);
        graph = graph.WithNode(WithSpec(review, spec =>
            spec[DelegateNodeDefaults.InputTransformersKey] = new JsonObject
            {
                [review.Inputs[0].Id.ToString("D")] = "transform",
            }
        ));
        var run = new Run(graph, workspace: "repos/app");
        run.Transformers.Input = (input, portName) =>
            new JsonObject
            {
                ["data"] = new JsonObject { ["title"] = $"from {portName}" },
                ["workspace"] = "repos/other",
            };

        await run.Advance();

        var scheduled = run.Bus.Scheduled.Single();
        scheduled.Workspace.ShouldBe("repos/other");
        scheduled.Data["title"]!.GetValue<string>().ShouldBe("from in");
        run.Transformers.InputCalls.Single()!["workspace"]!.GetValue<string>().ShouldBe("repos/app");
    }

    [Fact]
    public async Task sub_workflow_repositories_are_checked_as_registered_repository_ids()
    {
        var graph = Linear();
        var review = graph.Nodes.Single(DelegateNodeDefaults.IsExecuteWorkflow);
        var run = new Run(graph.WithNode(WithSpec(review, spec =>
            spec[DelegateNodeDefaults.InputTransformersKey] = new JsonObject
            {
                [review.Inputs[0].Id.ToString("D")] = "transform",
            }
        )));
        run.Catalog.InputSchema = "{pr:number;repository:Repository}";
        run.Transformers.Input = (_, _) =>
            new JsonObject
            {
                ["data"] = new JsonObject { ["pr"] = 1, ["repository"] = "6f0c2a52-4d39-4bc1-9a0e-2f4f1a6b7c11" },
            };

        await run.Advance();

        run.Bus.FailReasons.ShouldBeEmpty();
        run.Bus.Scheduled.Single().Data["repository"]!.GetValue<string>().ShouldBe("6f0c2a52-4d39-4bc1-9a0e-2f4f1a6b7c11");
    }

    [Fact]
    public async Task output_transformer_receives_the_sub_output_and_triggering_input()
    {
        var graph = Linear();
        var review = graph.Nodes.Single(DelegateNodeDefaults.IsExecuteWorkflow);
        graph = graph.WithNode(WithSpec(review, spec => spec[DelegateNodeDefaults.OutputTransformerKey] = "transform"));
        var run = new Run(graph, workspace: "repos/app");
        run.Transformers.Output = (output, input, portName, workspace) =>
            new JsonObject
            {
                ["data"] = new JsonObject
                {
                    ["approved"] = output!["approved"]!.DeepClone(),
                    ["pr"] = input!["data"]!["pr"]!.DeepClone(),
                },
                ["workspace"] = workspace,
            };

        await run.Advance();
        await run.CompleteActive(new JsonObject { ["approved"] = false });

        var step = run.State.Steps[0];
        step.Output!["data"]!["approved"]!.GetValue<bool>().ShouldBeFalse();
        step.Output["data"]!["pr"]!.GetValue<int>().ShouldBe(1);
        step.Output["workspace"]!.GetValue<string>().ShouldBe("repos/app");
    }

    [Fact]
    public async Task multiple_edges_ask_the_router_and_follow_cycles()
    {
        var run = new Run(ReviewLoop());
        run.Router.Answers.Enqueue(FixWorkflowId.ToString("D"));
        run.Router.Answers.Enqueue(DelegateNodeStyle.Output);

        await run.Advance();
        await run.CompleteActive(new JsonObject { ["data"] = new JsonObject { ["approved"] = false } });
        await run.CompleteActive(new JsonObject { ["data"] = new JsonObject { ["fixed"] = true } });
        await run.CompleteActive(new JsonObject { ["data"] = new JsonObject { ["approved"] = true } });

        run.Router.Requests.Count.ShouldBe(2);
        run.Router.Requests[0].Candidates.Select(c => c.Key).ShouldBe([FixWorkflowId.ToString("D"), DelegateNodeStyle.Output]);
        run.Bus.Scheduled.Select(s => s.WorkflowId).ShouldBe([ReviewWorkflowId, FixWorkflowId, ReviewWorkflowId]);
        run.State.Steps.Select(s => s.NodeName).ShouldBe(["review", "fix", "review", "Output"]);
        run.State.Steps[1].Decision!.Workflow.ShouldBe(FixWorkflowId.ToString("D"));
        run.State.Steps[1].Decision!.Reasoning.ShouldNotBeNullOrWhiteSpace();
        run.State.Steps[2].Decision.ShouldBeNull();
        run.State.Steps[3].Decision!.Workflow.ShouldBe(DelegateNodeStyle.Output);
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Succeeded);
    }

    [Fact]
    public async Task an_execute_node_can_route_back_to_itself()
    {
        var loop = DelegateWorkflowGraphValidationTests.SelfLoop();
        var run = new Run(new Graph(loop.Nodes, loop.Connections));
        run.Router.Answers.Enqueue(ReviewWorkflowId.ToString("D"));
        run.Router.Answers.Enqueue(DelegateNodeStyle.Output);

        await run.Advance();
        await run.CompleteActive(new JsonObject { ["data"] = new JsonObject { ["approved"] = false } });
        await run.CompleteActive(new JsonObject { ["data"] = new JsonObject { ["approved"] = true } });

        run.Router.Requests[0].Candidates.Select(c => c.Key).ShouldBe([ReviewWorkflowId.ToString("D"), DelegateNodeStyle.Output]);
        run.Bus.Scheduled.Select(s => s.WorkflowId).ShouldBe([ReviewWorkflowId, ReviewWorkflowId]);
        run.Bus.Scheduled[1].Data["approved"]!.GetValue<bool>().ShouldBeFalse();
        run.State.Steps.Select(s => s.NodeName).ShouldBe(["review", "review", "Output"]);
        run.State.Steps[1].TriggeringPortId.ShouldBe(loop.Review.Inputs[1].Id);
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Succeeded);
    }

    [Fact]
    public async Task router_failure_fails_the_root()
    {
        var run = new Run(ReviewLoop());
        run.Router.Failure = new RoutingException("no idea");

        await run.Advance();
        await run.CompleteActive(new JsonObject { ["data"] = new JsonObject() });

        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Failed);
        run.Bus.FailReasons.Single().ShouldContain("Could not route");
    }

    [Fact]
    public async Task an_answer_outside_the_candidates_fails_the_root()
    {
        var run = new Run(ReviewLoop());
        run.Router.Answers.Enqueue("somewhere-else");

        await run.Advance();
        await run.CompleteActive(new JsonObject { ["data"] = new JsonObject() });

        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Failed);
        run.Bus.FailReasons.Single().ShouldContain("is not a candidate");
    }

    [Fact]
    public async Task a_failed_sub_workflow_fails_the_root()
    {
        var run = new Run(Linear());

        await run.Advance();
        run.Bus.Statuses[run.Bus.Scheduled.Single().WorkItemId] = TrackedWorkItemStatuses.Failed;
        await run.Advance();

        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Failed);
        run.Bus.FailReasons.Single().ShouldContain("failed");
    }

    [Fact]
    public async Task a_canceled_sub_workflow_cancels_the_root()
    {
        var run = new Run(Linear());

        await run.Advance();
        run.Bus.Statuses[run.Bus.Scheduled.Single().WorkItemId] = TrackedWorkItemStatuses.Canceled;
        await run.Advance();

        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Canceled);
    }

    [Fact]
    public async Task a_running_sub_workflow_leaves_the_root_waiting()
    {
        var run = new Run(Linear());

        await run.Advance();
        await run.Advance();

        run.Bus.Scheduled.Count.ShouldBe(1);
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Executing);
        run.State.ActiveSubWorkItemId.ShouldBe(run.Bus.Scheduled.Single().WorkItemId);
    }

    [Fact]
    public async Task stops_a_runaway_cycle_at_max_steps()
    {
        var run = new Run(ReviewLoop(), maxSteps: 3);
        for (var i = 0; i < 10; i++)
        {
            run.Router.Answers.Enqueue(FixWorkflowId.ToString("D"));
        }

        await run.Advance();
        for (var i = 0; i < 3; i++)
        {
            await run.CompleteActive(new JsonObject { ["data"] = new JsonObject() });
        }

        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Failed);
        run.Bus.FailReasons.Single().ShouldContain("limit of 3 steps");
        run.Bus.Scheduled.Count.ShouldBe(3);
    }

    [Fact]
    public async Task a_terminal_root_is_left_alone()
    {
        var run = new Run(Linear());
        run.Bus.Statuses[run.RootId] = TrackedWorkItemStatuses.Canceled;

        await run.Advance();

        run.Bus.Scheduled.ShouldBeEmpty();
    }

    [Fact]
    public async Task a_gate_that_is_not_ready_waits_and_polls_again()
    {
        var run = new Run(Gated());
        run.Gates.Answers.Enqueue(new DelegateGateResult(false, null, null));

        await run.Advance();

        run.Bus.Scheduled.ShouldBeEmpty();
        run.Scheduler.Scheduled.ShouldBe([(run.RootId, AdvanceDelegateWorkflowExecutionHandler.GatePollInterval)]);
        run.State.ActiveKind.ShouldBe(DelegateExecutionState.Kinds.Gate);
        run.State.ActiveSubWorkItemId.ShouldBeNull();
        run.Gates.Calls.Single()["in"]!["data"]!["pr"]!.GetValue<int>().ShouldBe(1);
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Executing);
    }

    [Fact]
    public async Task a_ready_gate_passes_the_incoming_value_through_and_continues()
    {
        var run = new Run(Gated());
        run.Gates.Answers.Enqueue(new DelegateGateResult(false, null, null));

        await run.Advance();
        await run.Advance();

        run.Gates.Calls.Count.ShouldBe(2);
        run.Bus.Scheduled.Single().WorkflowId.ShouldBe(ReviewWorkflowId);
        run.Bus.Scheduled.Single().Data["pr"]!.GetValue<int>().ShouldBe(1);
        var step = run.State.Steps.Single();
        step.Kind.ShouldBe(DelegateExecutionState.Kinds.Gate);
        step.NodeName.ShouldBe(DelegateNodeDefaults.GateName);
        step.SubWorkItemId.ShouldBeNull();
        step.Output!["data"]!["pr"]!.GetValue<int>().ShouldBe(1);
        run.State.ActiveKind.ShouldBe(DelegateExecutionState.Kinds.Workflow);
    }

    [Fact]
    public async Task a_ready_gate_forwards_the_value_it_sets_on_its_output()
    {
        var run = new Run(Gated());
        run.Gates.Answers.Enqueue(
            new DelegateGateResult(
                true,
                new JsonObject { ["out"] = new JsonObject { ["data"] = new JsonObject { ["pr"] = 42 } } },
                null
            )
        );

        await run.Advance();

        run.Scheduler.Scheduled.ShouldBeEmpty();
        run.Bus.Scheduled.Single().Data["pr"]!.GetValue<int>().ShouldBe(42);
        run.State.Steps.Single().Output!["data"]!["pr"]!.GetValue<int>().ShouldBe(42);
    }

    [Fact]
    public async Task a_failing_gate_script_fails_the_root()
    {
        var run = new Run(Gated());
        run.Gates.Answers.Enqueue(new DelegateGateResult(false, null, "gate script failed: nope"));

        await run.Advance();

        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Failed);
        run.Bus.FailReasons.Single().ShouldContain("nope");
        run.Scheduler.Scheduled.ShouldBeEmpty();
    }

    [Fact]
    public async Task a_waiting_gate_announces_the_stop_once_and_the_clear_when_it_opens()
    {
        var run = new Run(Gated());
        var gateId = run.Graph.Nodes.Single(DelegateNodeDefaults.IsGate).Id;
        run.Gates.Answers.Enqueue(new DelegateGateResult(false, null, null));
        run.Gates.Answers.Enqueue(new DelegateGateResult(false, null, null));

        await run.Advance();
        await run.Advance();

        var stopped = run.Bus.Published.OfType<WorkItemStoppedAtGate>().Single();
        stopped.WorkItemId.ShouldBe(run.RootId);
        stopped.GateNodeId.ShouldBe(gateId);
        stopped.GateName.ShouldBe(DelegateNodeDefaults.GateName);
        run.Bus.Published.OfType<WorkItemGateCleared>().ShouldBeEmpty();

        await run.Advance();

        var cleared = run.Bus.Published.OfType<WorkItemGateCleared>().Single();
        cleared.WorkItemId.ShouldBe(run.RootId);
        cleared.GateNodeId.ShouldBe(gateId);
    }

    [Fact]
    public async Task a_gate_that_opens_immediately_announces_no_stop()
    {
        var run = new Run(Gated());

        await run.Advance();

        run.Bus.Published.OfType<WorkItemStoppedAtGate>().ShouldBeEmpty();
        run.Bus.Published.OfType<WorkItemGateCleared>().ShouldBeEmpty();
    }

    [Fact]
    public async Task each_step_announces_its_progress()
    {
        var run = new Run(Gated());

        await run.Advance();

        run.Bus.Published.OfType<WorkItemProgressed>()
            .Select(p => (p.WorkItemId, p.StepIndex, p.StepName))
            .ShouldBe([(run.RootId, 0, DelegateNodeDefaults.GateName), (run.RootId, 1, "review")]);
    }

    [Fact]
    public async Task a_gate_with_several_edges_asks_the_router()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var gate = DelegateNodeDefaults.CreateGateNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review");
        var output = DelegateNodeDefaults.CreateOutputNode();
        var run = new Run(
            new Graph(
                [entry, gate, review, output],
                [
                    DelegateWorkflowGraphValidationTests.Conn(entry.Outputs[0].Id, gate.Inputs[0].Id),
                    DelegateWorkflowGraphValidationTests.Conn(gate.Outputs[0].Id, review.Inputs[0].Id),
                    DelegateWorkflowGraphValidationTests.Conn(gate.Outputs[0].Id, output.Inputs[0].Id),
                ]
            )
        );
        run.Router.Answers.Enqueue(DelegateNodeStyle.Output);

        await run.Advance();

        run.Router.Requests.Single().Candidates.Select(c => c.Key).ShouldBe([ReviewWorkflowId.ToString("D"), DelegateNodeStyle.Output]);
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Succeeded);
        run.State.Steps.Select(s => s.Kind).ShouldBe([DelegateExecutionState.Kinds.Gate, null]);
    }

    [Fact]
    public async Task routing_to_a_gate_uses_its_node_id_as_the_candidate_key()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var gate = DelegateNodeDefaults.CreateGateNode();
        var output = DelegateNodeDefaults.CreateOutputNode() with
        {
            Inputs =
            [
                new DelegateWorkflowPort { Id = Guid.NewGuid(), Name = "in", Schema = "unknown" },
                new DelegateWorkflowPort { Id = Guid.NewGuid(), Name = "in2", Schema = "unknown" },
            ],
        };
        var run = new Run(
            new Graph(
                [entry, gate, output],
                [
                    DelegateWorkflowGraphValidationTests.Conn(entry.Outputs[0].Id, gate.Inputs[0].Id),
                    DelegateWorkflowGraphValidationTests.Conn(entry.Outputs[0].Id, output.Inputs[0].Id),
                    DelegateWorkflowGraphValidationTests.Conn(gate.Outputs[0].Id, output.Inputs[1].Id),
                ]
            )
        );
        run.Router.Answers.Enqueue(gate.Id.ToString("D"));

        await run.Advance();

        run.Router.Requests.Single().Candidates.Select(c => c.Key).ShouldBe([gate.Id.ToString("D"), DelegateNodeStyle.Output]);
        run.State.Steps[0].Decision!.Workflow.ShouldBe(gate.Id.ToString("D"));
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Succeeded);
    }

    [Fact]
    public async Task gate_passes_count_toward_max_steps()
    {
        var run = new Run(Gated(), maxSteps: 1);

        await run.Advance();

        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Failed);
        run.Bus.FailReasons.Single().ShouldContain("limit of 1 steps");
        run.Bus.Scheduled.ShouldBeEmpty();
    }

    [Fact]
    public async Task a_waiting_gate_rechecks_after_its_own_poll_interval()
    {
        var graph = Gated();
        var gate = graph.Nodes.Single(DelegateNodeDefaults.IsGate);
        var run = new Run(graph.WithNode(WithSpec(gate, spec => spec[DelegateNodeDefaults.GatePollIntervalKey] = 60)));
        run.Gates.Answers.Enqueue(new DelegateGateResult(false, null, null));

        await run.Advance();

        run.Scheduler.Scheduled.ShouldBe([(run.RootId, TimeSpan.FromSeconds(60))]);
    }

    [Fact]
    public async Task a_waiting_gate_publishes_the_arm_the_script_returned()
    {
        var run = new Run(Gated());
        var gateId = run.Graph.Nodes.Single(DelegateNodeDefaults.IsGate).Id;
        run.Gates.Answers.Enqueue(
            new DelegateGateResult(false, null, null)
            {
                Arm = new GateWakeArm
                {
                    Source = "github",
                    Match = new JsonObject
                    {
                        ["owner"] = "acme",
                        ["repo"] = "orchestraion",
                        ["pullNumber"] = 7,
                    },
                },
            }
        );

        await run.Advance();

        run.Gates.Identities.Single().ShouldBe((run.RootId, gateId));
        var arm = run.Bus.Published.OfType<ArmNodeWake>().Single();
        arm.WorkItemId.ShouldBe(run.RootId);
        arm.NodeId.ShouldBe(gateId);
        arm.Source.ShouldBe("github");
        arm.Match["pullNumber"]!.GetValue<int>().ShouldBe(7);
        run.Scheduler.Scheduled.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task a_gate_can_force_its_next_node_by_name()
    {
        var (graph, _, _) = Branching();
        var run = new Run(graph);
        run.Gates.Answers.Enqueue(new DelegateGateResult(true, null, null) { Navigate = "FIX" });

        await run.Advance();

        run.Router.Requests.ShouldBeEmpty();
        run.Bus.Scheduled.Single().WorkflowId.ShouldBe(FixWorkflowId);
        run.State.NextRoute.ShouldBeNull();
        var decision = run.State.ActiveDecision.ShouldNotBeNull();
        decision.Forced.ShouldBeTrue();
        decision.Workflow.ShouldBe(FixWorkflowId.ToString("D"));
        decision.Reasoning.ShouldBe("Gate 'Gate' navigated to 'fix'.");
    }

    [Fact]
    public async Task a_gate_can_force_its_next_node_by_id()
    {
        var (graph, _, output) = Branching();
        var run = new Run(graph);
        run.Gates.Answers.Enqueue(new DelegateGateResult(true, null, null) { Navigate = output.Id.ToString("D") });

        await run.Advance();

        run.Router.Requests.ShouldBeEmpty();
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Succeeded);
        run.State.Steps[^1].Decision!.Forced.ShouldBeTrue();
    }

    [Fact]
    public async Task a_deciding_gate_limits_the_router_to_its_allowed_targets()
    {
        var (graph, _, output) = Branching();
        var run = new Run(graph);
        run.Gates.Answers.Enqueue(
            new DelegateGateResult(true, null, null)
            {
                Navigate = DelegateGateResult.DecideNavigation,
                Allowed = ["fix", output.Id.ToString("D")],
            }
        );
        run.Router.Answers.Enqueue(DelegateNodeStyle.Output);

        await run.Advance();

        run.Router.Requests.Single().Candidates.Select(c => c.Key).ShouldBe([FixWorkflowId.ToString("D"), DelegateNodeStyle.Output]);
        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Succeeded);
        run.State.Steps[^1].Decision!.Forced.ShouldBeFalse();
    }

    [Fact]
    public async Task a_deciding_gate_with_one_allowed_target_navigates_directly()
    {
        var (graph, _, _) = Branching();
        var run = new Run(graph);
        run.Gates.Answers.Enqueue(
            new DelegateGateResult(true, null, null) { Navigate = DelegateGateResult.DecideNavigation, Allowed = ["review"] }
        );

        await run.Advance();

        run.Router.Requests.ShouldBeEmpty();
        run.Bus.Scheduled.Single().WorkflowId.ShouldBe(ReviewWorkflowId);
        run.State.ActiveDecision!.Forced.ShouldBeTrue();
    }

    [Fact]
    public async Task navigating_to_an_unconnected_node_fails_the_root()
    {
        var (graph, _, _) = Branching();
        var run = new Run(graph);
        run.Gates.Answers.Enqueue(new DelegateGateResult(true, null, null) { Navigate = "deploy" });

        await run.Advance();

        run.Bus.Statuses[run.RootId].ShouldBe(TrackedWorkItemStatuses.Failed);
        run.Bus.FailReasons.Single().ShouldContain("'deploy' is not a connected target");
        run.Router.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task a_gate_without_navigate_routes_as_usual()
    {
        var (graph, _, _) = Branching();
        var run = new Run(graph);
        run.Router.Answers.Enqueue(ReviewWorkflowId.ToString("D"));

        await run.Advance();

        run.Router.Requests.Single().Candidates.Count.ShouldBe(3);
        run.Bus.Scheduled.Single().WorkflowId.ShouldBe(ReviewWorkflowId);
        run.State.ActiveDecision!.Forced.ShouldBeFalse();
    }

    internal sealed record Graph(
        IReadOnlyList<DelegateWorkflowNode> Nodes,
        IReadOnlyList<DelegateWorkflowConnection> Connections
    )
    {
        public Graph WithNode(DelegateWorkflowNode node) =>
            this with { Nodes = Nodes.Select(n => n.Id == node.Id ? node : n).ToList() };
    }

    /// <summary>entry → review → output.</summary>
    static Graph Linear()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review");
        var output = DelegateNodeDefaults.CreateOutputNode();
        return new Graph(
            [entry, review, output],
            [
                DelegateWorkflowGraphValidationTests.Conn(entry.Outputs[0].Id, review.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(review.Outputs[0].Id, output.Inputs[0].Id),
            ]
        );
    }

    /// <summary>entry → gate → review → output.</summary>
    static Graph Gated()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var gate = DelegateNodeDefaults.CreateGateNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review");
        var output = DelegateNodeDefaults.CreateOutputNode();
        return new Graph(
            [entry, gate, review, output],
            [
                DelegateWorkflowGraphValidationTests.Conn(entry.Outputs[0].Id, gate.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(gate.Outputs[0].Id, review.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(review.Outputs[0].Id, output.Inputs[0].Id),
            ]
        );
    }

    /// <summary>entry → gate → (review | fix | output); review and fix → output.</summary>
    static (Graph Graph, DelegateWorkflowNode Gate, DelegateWorkflowNode Output) Branching()
    {
        var entry = DelegateNodeDefaults.CreateWorkItemInputNode();
        var gate = DelegateNodeDefaults.CreateGateNode();
        var review = DelegateNodeDefaults.CreateExecuteWorkflowNode(ReviewWorkflowId, "review");
        var fix = DelegateNodeDefaults.CreateExecuteWorkflowNode(FixWorkflowId, "fix");
        var output = DelegateNodeDefaults.CreateOutputNode();
        var graph = new Graph(
            [entry, gate, review, fix, output],
            [
                DelegateWorkflowGraphValidationTests.Conn(entry.Outputs[0].Id, gate.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(gate.Outputs[0].Id, review.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(gate.Outputs[0].Id, fix.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(gate.Outputs[0].Id, output.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(review.Outputs[0].Id, output.Inputs[0].Id),
                DelegateWorkflowGraphValidationTests.Conn(fix.Outputs[0].Id, output.Inputs[0].Id),
            ]
        );
        return (graph, gate, output);
    }

    static Graph ReviewLoop()
    {
        var loop = DelegateWorkflowGraphValidationTests.ReviewLoop();
        return new Graph(loop.Nodes, loop.Connections);
    }

    static DelegateWorkflowNode WithSpec(DelegateWorkflowNode node, Action<JsonObject> edit)
    {
        var spec = node.Definition!.Spec!.DeepClone().AsObject();
        edit(spec);
        return node with { Definition = node.Definition with { Spec = spec } };
    }

    sealed class Run
    {
        public Guid RootId { get; } = Guid.NewGuid();
        public Graph Graph { get; }
        public FakeBus Bus { get; } = new();
        public FakeRouter Router { get; } = new();
        public FakeTransformers Transformers { get; } = new();
        public FakeCatalog Catalog { get; } = new();
        public FakeGates Gates { get; } = new();
        public FakeScheduler Scheduler { get; } = new();
        public JsonObject RootMetadata => Bus.Ledgers[RootId].Metadata;
        public DelegateExecutionState State => DelegateExecutionState.TryRead(RootMetadata)!;

        public Task Advance() =>
            AdvanceDelegateWorkflowExecutionHandler.Handle(
                new AdvanceDelegateWorkflowExecution { RootWorkItemId = RootId },
                null!,
                null!,
                Bus,
                Transformers,
                Router,
                Catalog,
                Gates,
                Scheduler,
                Options.Create(new DelegateExecutionOptions { MaxSteps = _maxSteps })
            );

        /// <summary>Succeeds the active sub-workflow with <paramref name="output"/> and advances the root.</summary>
        public async Task CompleteActive(JsonNode output)
        {
            var subId = State.ActiveSubWorkItemId ?? throw new InvalidOperationException("No active sub-workflow.");
            Bus.Statuses[subId] = TrackedWorkItemStatuses.Succeeded;
            Bus.Ledgers[subId].Metadata[WorkflowOutputDefaults.MetadataWorkflowOutputKey] =
                WorkflowOutputDefaults.Envelope(output);
            await Advance();
        }

        readonly int _maxSteps;

        public Run(Graph graph, string? workspace = null, int maxSteps = 50)
        {
            _maxSteps = maxSteps;
            Graph = graph;
            var snapshot = new DelegateWorkflowSnapshot
            {
                Id = Guid.NewGuid(),
                Name = "delegate",
                Version = 1,
                Nodes = graph.Nodes,
                Connections = graph.Connections,
            };
            var workItem = new JsonObject { ["data"] = new JsonObject { ["pr"] = 1 } };
            if (workspace is not null)
            {
                workItem["workspace"] = workspace;
            }

            var metadata = DelegateWorkItemDefaults.AttachmentMetadata(snapshot.Id, workspace);
            metadata[DelegateWorkItemDefaults.MetadataDelegateWorkflowSnapshotKey] = snapshot.ToJson();
            metadata[DelegateWorkItemDefaults.MetadataDelegateExecutionStateKey] = new DelegateExecutionState
            {
                CurrentNodeId = graph.Nodes.Single(DelegateNodeDefaults.IsWorkItemInput).Id,
                CurrentValue = workItem,
            }.ToJson();
            Bus.Statuses[RootId] = TrackedWorkItemStatuses.Pending;
            Bus.Ledgers[RootId] = Ledger(RootId, new JsonObject { ["pr"] = 1 }, metadata);
        }
    }

    static GetWorkItemApi.Response Ledger(Guid id, JsonNode data, JsonObject metadata) =>
        new()
        {
            Id = id,
            Data = data,
            Status = "open",
            Metadata = metadata,
            Relationships = [],
        };

    sealed class FakeBus : IOrchestraionBus
    {
        public Dictionary<Guid, string> Statuses { get; } = [];
        public Dictionary<Guid, GetWorkItemApi.Response> Ledgers { get; } = [];
        public List<CreateAttachedWorkItemApi.Command> Scheduled { get; } = [];
        public List<string> FailReasons { get; } = [];

        public Task<TResponse> Request<TRequest, TResponse>(
            TRequest request,
            CancellationToken cancellationToken = default
        )
        {
            object response = request switch
            {
                GetTrackedWorkItemApi.Query q => Statuses.TryGetValue(q.Id, out var status)
                    ? new GetTrackedWorkItemApi.Response { Id = q.Id, Status = status }
                    : throw NotFound(q.Id),
                GetWorkItemApi.Query q => Ledgers.TryGetValue(q.Id, out var ledger)
                    ? ledger with { Metadata = ledger.Metadata.DeepClone().AsObject() }
                    : throw NotFound(q.Id),
                ReplaceWorkItemMetadataApi.Command c => Done(() =>
                    Ledgers[c.Id] = Ledgers[c.Id] with { Metadata = c.Metadata.DeepClone().AsObject() }
                ),
                BeginExecutingTrackedWorkItemApi.Command c => Done(() =>
                    Transition(c.Id, TrackedWorkItemStatuses.Pending, TrackedWorkItemStatuses.Executing)
                ),
                SucceedExecutingTrackedWorkItemApi.Command c => Done(() =>
                    Transition(c.Id, TrackedWorkItemStatuses.Executing, TrackedWorkItemStatuses.Succeeded)
                ),
                FailExecutingTrackedWorkItemApi.Command c => Done(() =>
                {
                    FailReasons.Add(c.Reason);
                    Transition(c.Id, TrackedWorkItemStatuses.Executing, TrackedWorkItemStatuses.Failed);
                }),
                ApplyCancelTrackedWorkItemApi.Command c => Done(() =>
                    Transition(c.Id, TrackedWorkItemStatuses.Executing, TrackedWorkItemStatuses.Canceled)
                ),
                CreateAttachedWorkItemApi.Command c => Done(() =>
                {
                    Scheduled.Add(c);
                    var metadata = new JsonObject { [WorkItemInputDefaults.MetadataWorkspaceKey] = c.Workspace };
                    Ledgers[c.WorkItemId] = Ledger(c.WorkItemId, c.Data.DeepClone(), metadata);
                    Statuses[c.WorkItemId] = TrackedWorkItemStatuses.Pending;
                }),
                _ => throw new InvalidOperationException($"Unexpected request {typeof(TRequest).Name}."),
            };
            return Task.FromResult((TResponse)response);
        }

        public List<object> Published { get; } = [];

        public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        {
            Published.Add(@event!);
            return Task.CompletedTask;
        }

        void Transition(Guid id, string expected, string next)
        {
            Statuses[id].ShouldBe(expected);
            Statuses[id] = next;
        }

        static object Done(Action action)
        {
            action();
            return Unit.Value;
        }

        static BusException NotFound(Guid id) =>
            new(new BusError { Code = BusErrorCodes.NotFound, Message = $"{id} not found" });
    }

    sealed class FakeRouter : IDelegateWorkflowRouter
    {
        public Queue<string> Answers { get; } = new();
        public List<RoutingRequest> Requests { get; } = [];
        public RoutingException? Failure { get; set; }

        public Task<DelegateExecutionState.Decision> SelectNext(
            RoutingRequest request,
            CancellationToken cancellationToken = default
        )
        {
            Requests.Add(request);
            if (Failure is not null)
            {
                throw Failure;
            }

            var workflow = Answers.Dequeue();
            return Task.FromResult(
                new DelegateExecutionState.Decision
                {
                    Workflow = workflow,
                    Reasoning = $"Routing to {workflow} because the state calls for it.",
                }
            );
        }
    }

    sealed class FakeTransformers : INodeTransformerRunner
    {
        public Func<JsonNode?, string, JsonNode?> Input { get; set; } = (input, _) => input?.DeepClone();
        public Func<JsonNode?, JsonNode?, string, string?, JsonNode?> Output { get; set; } =
            (output, _, _, _) => output?.DeepClone();
        public List<JsonNode?> InputCalls { get; } = [];

        public Task<TransformerResult> RunInputTransformer(
            string body,
            JsonNode? input,
            string portName,
            CancellationToken cancellationToken = default
        )
        {
            InputCalls.Add(input?.DeepClone());
            return Task.FromResult(new TransformerResult(Input(input, portName), null));
        }

        public Task<TransformerResult> RunOutputTransformer(
            string body,
            JsonNode? output,
            JsonNode? input,
            string portName,
            string? workspace,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(new TransformerResult(Output(output, input, portName, workspace), null));
    }

    sealed class FakeGates : IDelegateGateScriptRunner
    {
        public Queue<DelegateGateResult> Answers { get; } = new();
        public List<JsonObject> Calls { get; } = [];

        public List<(Guid WorkItemId, Guid NodeId)> Identities { get; } = [];

        public Task<DelegateGateResult> Run(
            string body,
            JsonObject inputs,
            Guid workItemId = default,
            Guid nodeId = default,
            CancellationToken cancellationToken = default
        )
        {
            Calls.Add(inputs.DeepClone().AsObject());
            Identities.Add((workItemId, nodeId));
            return Task.FromResult(Answers.Count > 0 ? Answers.Dequeue() : new DelegateGateResult(true, null, null));
        }
    }

    sealed class FakeScheduler : IDelegateAdvanceScheduler
    {
        public List<(Guid RootId, TimeSpan Delay)> Scheduled { get; } = [];

        public Task Schedule(AdvanceDelegateWorkflowExecution message, TimeSpan delay)
        {
            Scheduled.Add((message.RootWorkItemId, delay));
            return Task.CompletedTask;
        }
    }

    sealed class FakeCatalog : ISubWorkflowCatalog
    {
        public string InputSchema { get; set; } = "unknown";

        public Task<IReadOnlyDictionary<Guid, SubWorkflowShape>> Load(
            IEnumerable<Guid> workflowIds,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult<IReadOnlyDictionary<Guid, SubWorkflowShape>>(
                workflowIds.ToDictionary(id => id, id => new SubWorkflowShape(id, id.ToString("N"), InputSchema, "unknown"))
            );
    }
}
