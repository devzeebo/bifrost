extern alias DelegateWorkflow;
extern alias Secrets;

using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Secrets.Contracts;
using Secrets::Orchestraion.Secrets.Crypto;
using Shouldly;
using NodeDelegateGateScriptRunner = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.NodeDelegateGateScriptRunner;

namespace Orchestraion.Tests.DelegateWorkflows;

public class NodeDelegateGateScriptRunnerTests
{
    static readonly Guid ProjectId = Guid.Parse("9b7758c5-e26c-46f6-800a-fafe39edf721");

    [Fact]
    public async Task gate_reads_a_secret_through_its_own_socket()
    {
        var bus = new RevealingBus("ghp_secret");
        var runner = new NodeDelegateGateScriptRunner(bus);

        var result = await runner.Run(
            $$"""
            import { withSecret } from '{{SecretsHelperUrl()}}'
            export async function handler() {
              const token = await withSecret('github-api-key', { projectId: '{{ProjectId}}' }, (value) => value)
              return { ready: true, outputs: { out: { length: token.length } } }
            }
            """,
            new JsonObject()
        );

        result.Error.ShouldBeNull();
        result.Outputs!["out"]!["length"]!.GetValue<int>().ShouldBe("ghp_secret".Length);
        var query = bus.Queries.ShouldHaveSingleItem();
        query.Name.ShouldBe("github-api-key");
        query.ProjectId.ShouldBe(ProjectId);
    }

    [Fact]
    public async Task without_a_bus_withSecret_fails_the_gate()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run(
            $$"""
            import { withSecret } from '{{SecretsHelperUrl()}}'
            export async function handler() {
              await withSecret('github-api-key', (value) => value)
              return { ready: true }
            }
            """,
            new JsonObject()
        );

        result.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task gate_receives_work_item_and_node_identity()
    {
        var runner = new NodeDelegateGateScriptRunner();
        var workItemId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var nodeId = Guid.Parse("11111111-2222-3333-4444-555555555555");

        var result = await runner.Run(
            """
            export function handler({ workItemId, nodeId }) {
              return { ready: true, outputs: { out: { workItemId, nodeId } } };
            }
            """,
            new JsonObject(),
            workItemId,
            nodeId
        );

        result.Error.ShouldBeNull();
        result.Outputs!["out"]!["workItemId"]!.GetValue<string>().ShouldBe(workItemId.ToString("D"));
        result.Outputs!["out"]!["nodeId"]!.GetValue<string>().ShouldBe(nodeId.ToString("D"));
    }

    [Fact]
    public async Task gate_can_return_an_arm()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run(
            """
            export function handler() {
              return { ready: false, arm: { source: 'github', match: { owner: 'acme', repo: 'widgets', pullNumber: 7 } } };
            }
            """,
            new JsonObject()
        );

        result.Error.ShouldBeNull();
        result.Ready.ShouldBeFalse();
        result.Arm.ShouldNotBeNull();
        result.Arm.Source.ShouldBe("github");
        result.Arm.Match["owner"]!.GetValue<string>().ShouldBe("acme");
        result.Arm.Match["pullNumber"]!.GetValue<int>().ShouldBe(7);
    }

    [Fact]
    public async Task gate_receives_inputs_and_returns_ready_and_outputs()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run(
            """
            export function handler({ inputs }) {
              return { ready: true, outputs: { out: { pr: inputs.in.data.pr + 1 } } };
            }
            """,
            new JsonObject { ["in"] = new JsonObject { ["data"] = new JsonObject { ["pr"] = 7 } } }
        );

        result.Error.ShouldBeNull();
        result.Ready.ShouldBeTrue();
        result.Outputs!["out"]!["pr"]!.GetValue<int>().ShouldBe(8);
    }

    [Fact]
    public async Task gate_without_ready_is_ready()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run("export default () => ({})", new JsonObject());

        result.Succeeded.ShouldBeTrue();
        result.Ready.ShouldBeTrue();
        result.Outputs.ShouldBeNull();
    }

    [Fact]
    public async Task gate_can_report_not_ready()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run("export function handler() { return { ready: false } }", new JsonObject());

        result.Succeeded.ShouldBeTrue();
        result.Ready.ShouldBeFalse();
    }

    [Fact]
    public async Task a_non_boolean_ready_is_an_error()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run("export function handler() { return { ready: 'yes' } }", new JsonObject());

        result.Succeeded.ShouldBeFalse();
        result.Error!.ShouldContain("'ready' must be a boolean");
    }

    [Fact]
    public async Task a_throwing_gate_reports_its_error()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run("export function handler() { throw new Error('nope') }", new JsonObject());

        result.Succeeded.ShouldBeFalse();
        var error = result.Error.ShouldNotBeNull();
        error.ShouldContain("gate script failed");
        error.ShouldContain("nope");
    }

    [Fact]
    public async Task gate_can_force_a_navigation()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run("export default () => ({ ready: true, navigate: ' Fix ' })", new JsonObject());

        result.Succeeded.ShouldBeTrue();
        result.Navigate.ShouldBe("Fix");
        result.Allowed.ShouldBeNull();
    }

    [Fact]
    public async Task gate_can_let_the_router_decide_among_allowed_targets()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run(
            "export default () => ({ navigate: 'Decide', allowed: ['Fix', ' Output '] })",
            new JsonObject()
        );

        result.Succeeded.ShouldBeTrue();
        result.Navigate.ShouldBe("decide");
        result.Allowed.ShouldBe(["Fix", "Output"]);
    }

    [Fact]
    public async Task decide_without_allowed_is_an_error()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run("export default () => ({ navigate: 'decide' })", new JsonObject());

        result.Error!.ShouldContain("requires 'allowed'");
    }

    [Fact]
    public async Task allowed_without_decide_is_an_error()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run("export default () => ({ navigate: 'Fix', allowed: ['Fix'] })", new JsonObject());

        result.Error!.ShouldContain("'allowed' requires");
    }

    [Fact]
    public async Task an_empty_allowed_list_is_an_error()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run("export default () => ({ navigate: 'decide', allowed: [] })", new JsonObject());

        result.Error!.ShouldContain("'allowed' must be a non-empty array");
    }

    [Fact]
    public async Task a_non_string_navigate_is_an_error()
    {
        var runner = new NodeDelegateGateScriptRunner();

        var result = await runner.Run("export default () => ({ navigate: 3 })", new JsonObject());

        result.Error!.ShouldContain("'navigate' must be a non-empty string");
    }

    static string SecretsHelperUrl()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var helper = Path.Combine(dir.FullName, "docker", "secrets.mjs");
            if (File.Exists(helper))
            {
                return new Uri(helper).AbsoluteUri;
            }
        }

        throw new InvalidOperationException("docker/secrets.mjs was not found above the test output.");
    }

    sealed class RevealingBus(string value) : IOrchestraionBus
    {
        public List<RevealSecretApi.Query> Queries { get; } = [];

        public Task<TResponse> Request<TRequest, TResponse>(
            TRequest request,
            CancellationToken cancellationToken = default
        )
        {
            var query = request as RevealSecretApi.Query
                ?? throw new InvalidOperationException($"Unexpected request {typeof(TRequest).Name}.");
            Queries.Add(query);
            var scope = query.ProjectId?.ToString("D") ?? "";
            object response = new RevealSecretApi.Response
            {
                Envelope = SecretEnvelopeCrypto.Seal(query.PublicKey, value, $"reveal:{query.Name}:{scope}"),
            };
            return Task.FromResult((TResponse)response);
        }

        public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
