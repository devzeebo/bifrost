extern alias DelegateWorkflow;

using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.Ai;
using Shouldly;
using ModelDelegateWorkflowRouter = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.ModelDelegateWorkflowRouter;
using RoutingCandidate = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.RoutingCandidate;
using RoutingException = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.RoutingException;
using RoutingRequest = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.RoutingRequest;

namespace Orchestraion.Tests.DelegateWorkflows;

public class ModelDelegateWorkflowRouterTests
{
    const string FixKey = "aaaaaaaa-0000-0000-0000-000000000002";

    [Fact]
    public async Task returns_the_chosen_candidate_and_reasoning()
    {
        var model = new ScriptedModelClient($$"""{"workflow":"{{FixKey}}","reasoning":" The review asked for changes. "}""");
        var router = new ModelDelegateWorkflowRouter(model);

        var decision = await router.SelectNext(Request());

        decision.Workflow.ShouldBe(FixKey);
        decision.Reasoning.ShouldBe("The review asked for changes.");
    }

    [Fact]
    public async Task requests_strict_structured_output_limited_to_the_candidates()
    {
        var model = new ScriptedModelClient($$"""{"workflow":"output","reasoning":"Done."}""");
        var router = new ModelDelegateWorkflowRouter(model);

        await router.SelectNext(Request());

        var format = model.Requests.Single().TextFormat.ShouldNotBeNull();
        format.Name.ShouldBe(ModelDelegateWorkflowRouter.FormatName);
        format.Strict.ShouldBeTrue();
        var schema = JsonNode.Parse(format.Schema.GetRawText())!;
        schema["required"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["workflow", "reasoning"]);
        schema["properties"]!["workflow"]!["enum"]!
            .AsArray()
            .Select(n => n!.GetValue<string>())
            .ShouldBe([FixKey, "output"]);
        schema["properties"]!["reasoning"]!["description"]!.GetValue<string>().ShouldContain("3-5 sentences");
    }

    [Fact]
    public async Task prompt_includes_the_question_candidates_and_state()
    {
        var model = new ScriptedModelClient($$"""{"workflow":"output","reasoning":"Done."}""");
        var router = new ModelDelegateWorkflowRouter(model);

        await router.SelectNext(Request());

        var prompt = model.Requests.Single().Input.Single().GetProperty("content").GetString()!;
        prompt.ShouldContain(ModelDelegateWorkflowRouter.Question);
        prompt.ShouldContain("Fix the change");
        prompt.ShouldContain("\"approved\": false");
    }

    [Fact]
    public async Task rejects_an_answer_outside_the_candidates()
    {
        var model = new ScriptedModelClient("""{"workflow":"somewhere-else","reasoning":"?"}""");
        var router = new ModelDelegateWorkflowRouter(model);

        var ex = await Should.ThrowAsync<RoutingException>(() => router.SelectNext(Request()));
        ex.Message.ShouldContain("not one of the candidates");
    }

    [Fact]
    public async Task rejects_an_answer_that_is_not_json()
    {
        var router = new ModelDelegateWorkflowRouter(new ScriptedModelClient("fix it"));

        var ex = await Should.ThrowAsync<RoutingException>(() => router.SelectNext(Request()));
        ex.Message.ShouldContain("not valid JSON");
    }

    [Fact]
    public async Task wraps_model_failures()
    {
        var router = new ModelDelegateWorkflowRouter(
            new ScriptedModelClient(new ModelClientException("upstream down"))
        );

        var ex = await Should.ThrowAsync<RoutingException>(() => router.SelectNext(Request()));
        ex.Message.ShouldContain("upstream down");
    }

    static RoutingRequest Request() =>
        new()
        {
            RootWorkItemId = Guid.NewGuid(),
            DelegateWorkflowName = "review loop",
            Candidates =
            [
                new RoutingCandidate(FixKey, "fix", "Fix the change"),
                new RoutingCandidate("output", "Output", "Finish."),
            ],
            CurrentValue = new JsonObject { ["data"] = new JsonObject { ["approved"] = false } },
            InitialData = new JsonObject { ["pr"] = 1 },
        };

    sealed class ScriptedModelClient : IModelClient
    {
        public List<ModelRequest> Requests { get; } = [];

        public Task<ModelResponse> CreateResponse(ModelRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            if (_failure is not null)
            {
                throw _failure;
            }

            return Task.FromResult(
                new ModelResponse
                {
                    Status = "completed",
                    Output =
                    [
                        JsonSerializer.SerializeToElement(
                            new
                            {
                                type = "message",
                                role = "assistant",
                                content = new[] { new { type = "output_text", text = _outputText } },
                            }
                        ),
                    ],
                }
            );
        }

        readonly string? _outputText;
        readonly Exception? _failure;

        public ScriptedModelClient(string outputText) => _outputText = outputText;

        public ScriptedModelClient(Exception failure) => _failure = failure;
    }
}
