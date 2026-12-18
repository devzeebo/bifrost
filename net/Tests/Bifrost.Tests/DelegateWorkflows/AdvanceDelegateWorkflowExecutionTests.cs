extern alias DelegateWorkflow;

using System.Text.Json.Nodes;
using Bifrost.DelegateWorkflow.Contracts;
using Bifrost.MessageBus;
using Bifrost.Orchestrator.Contracts;
using Bifrost.Workflows.Contracts;
using Bifrost.WorkItems.Contracts;
using Microsoft.Extensions.Options;
using Shouldly;
using AdvanceDelegateWorkflowExecution = DelegateWorkflow::Bifrost.DelegateWorkflow.Execution.AdvanceDelegateWorkflowExecution;
using AdvanceDelegateWorkflowExecutionHandler = DelegateWorkflow::Bifrost.DelegateWorkflow.Execution.AdvanceDelegateWorkflowExecutionHandler;
using DelegateExecutionOptions = DelegateWorkflow::Bifrost.DelegateWorkflow.Execution.DelegateExecutionOptions;
using DelegateWorkflowSnapshot = DelegateWorkflow::Bifrost.DelegateWorkflow.Execution.DelegateWorkflowSnapshot;
using IDelegateWorkflowRouter = DelegateWorkflow::Bifrost.DelegateWorkflow.Execution.IDelegateWorkflowRouter;
using INodeTransformerRunner = DelegateWorkflow::Bifrost.DelegateWorkflow.Execution.INodeTransformerRunner;
using ISubWorkflowCatalog = DelegateWorkflow::Bifrost.DelegateWorkflow.ValueObjects.ISubWorkflowCatalog;
using RoutingException = DelegateWorkflow::Bifrost.DelegateWorkflow.Execution.RoutingException;
using RoutingRequest = DelegateWorkflow::Bifrost.DelegateWorkflow.Execution.RoutingRequest;
using SubWorkflowShape = DelegateWorkflow::Bifrost.DelegateWorkflow.ValueObjects.SubWorkflowShape;
using TransformerResult = DelegateWorkflow::Bifrost.DelegateWorkflow.Execution.TransformerResult;

namespace Bifrost.Tests.DelegateWorkflows;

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
        public FakeBus Bus { get; } = new();
        public FakeRouter Router { get; } = new();
        public FakeTransformers Transformers { get; } = new();
        public FakeCatalog Catalog { get; } = new();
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

    sealed class FakeBus : IBifrostBus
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

        public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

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
