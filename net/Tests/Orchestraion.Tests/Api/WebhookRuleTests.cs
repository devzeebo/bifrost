extern alias GitHub;

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.DelegateWorkflow.Contracts;
using Orchestraion.GitHub.Contracts;
using Orchestraion.Wake.Contracts;
using Orchestraion.Workflows.Contracts;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Orchestraion.Tests.Api;

[Collection("github-api")]
public class WebhookRuleTests(GitHubApiFactory factory)
{
    const string Secret = "hook-secret";
    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    [Fact]
    public async Task create_list_get_save_and_delete_round_trip()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid();
        var workflowId = Guid.NewGuid();
        var created = RuleBody(id, "Push", workflowId, data: new { title = "from-rule" }, payloadField: "payload");

        (await Post(client, "/create-webhook-rule", created)).ShouldBe(HttpStatusCode.NoContent);

        var listed = await Query<ListResponse>(client, "/list-webhook-rules");
        listed.Items.ShouldContain(item => item.Id == id && item.Event == "push" && item.PayloadField == "payload");

        var loaded = await Query<RuleResponse>(client, $"/get-webhook-rule/{id}");
        loaded.WorkflowId.ShouldBe(workflowId);
        loaded.Data["title"]!.GetValue<string>().ShouldBe("from-rule");
        loaded.Owner.ShouldBeNull();
        loaded.Repo.ShouldBeNull();
        loaded.Actions.ShouldBeEmpty();

        var saved = RuleBody(
            id,
            "issues",
            workflowId,
            owner: "acme",
            repo: "widgets",
            data: new { title = "updated" },
            payloadField: "hook"
        );
        (await Post(client, "/save-webhook-rule", saved)).ShouldBe(HttpStatusCode.NoContent);

        var updated = await Query<RuleResponse>(client, $"/get-webhook-rule/{id}");
        updated.Event.ShouldBe("issues");
        updated.Owner.ShouldBe("acme");
        updated.Repo.ShouldBe("widgets");
        updated.PayloadField.ShouldBe("hook");
        updated.Data["title"]!.GetValue<string>().ShouldBe("updated");
        updated.Actions.ShouldBeEmpty();

        (await Post(client, "/delete-webhook-rule", new { id })).ShouldBe(HttpStatusCode.NoContent);
        (await QueryRaw(client, $"/get-webhook-rule/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task save_rejects_a_payload_field_already_on_the_static_data()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/create-webhook-rule",
            RuleBody(Guid.NewGuid(), "push", Guid.NewGuid(), data: new { payload = "taken" }, payloadField: "payload")
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<Problem>();
        problem.ShouldNotBeNull();
        problem.Detail.ShouldContain("already exists");
    }

    [Fact]
    public async Task a_matching_push_starts_an_attached_workflow_with_the_payload_field()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Published.Clear();
        factory.Bus.Requested.Clear();
        var client = factory.CreateClient();
        var ruleId = Guid.NewGuid();
        var workflowId = Guid.NewGuid();
        var repo = $"hooks-{ruleId:N}";
        (
            await Post(
                client,
                "/create-webhook-rule",
                RuleBody(
                    ruleId,
                    "push",
                    workflowId,
                    owner: "acme",
                    repo: repo,
                    data: new { title = "keep-me" },
                    payloadField: "payload"
                )
            )
        ).ShouldBe(HttpStatusCode.NoContent);

        var body = PushPayload("acme", repo, "abc123");
        var delivery = $"delivery-{ruleId:N}";
        var response = await Hook(client, body, "push", Sign(body, Secret), delivery);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory.Bus.Published.OfType<GitHubWebhookReceived>().ShouldBeEmpty();
        var started = factory
            .Bus.Requested.OfType<CreateAttachedWorkItemApi.Command>()
            .Where(command => command.WorkflowId == workflowId)
            .ShouldHaveSingleItem();
        started.WorkflowId.ShouldBe(workflowId);
        started.Actor.ShouldBe("github");
        started.Reason.ShouldContain("push");
        started.Reason.ShouldContain(delivery);
        started.Status.ShouldBe("pending");
        var data = started.Data.ShouldBeOfType<JsonObject>();
        data["title"]!.GetValue<string>().ShouldBe("keep-me");
        data["payload"]!["after"]!.GetValue<string>().ShouldBe("abc123");
        started.WorkItemId.ShouldBe(WorkItemId(delivery, ruleId));
    }

    [Fact]
    public async Task a_matching_delegate_rule_uses_create_attached_delegate_work_item()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Requested.Clear();
        var client = factory.CreateClient();
        var ruleId = Guid.NewGuid();
        var workflowId = Guid.NewGuid();
        var repo = $"delegate-{ruleId:N}";
        (
            await Post(
                client,
                "/create-webhook-rule",
                RuleBody(
                    ruleId,
                    "issues",
                    workflowId,
                    owner: "acme",
                    repo: repo,
                    targetKind: "delegate-workflow",
                    payloadField: "hook"
                )
            )
        ).ShouldBe(HttpStatusCode.NoContent);

        var body = RepoPayload("acme", repo);
        var response = await Hook(client, body, "issues", Sign(body, Secret), $"delivery-{ruleId:N}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var started = factory
            .Bus.Requested.OfType<CreateAttachedDelegateWorkItemApi.Command>()
            .Where(command => command.DelegateWorkflowId == workflowId)
            .ShouldHaveSingleItem();
        started.DelegateWorkflowId.ShouldBe(workflowId);
        started.Data.ShouldBeOfType<JsonObject>()["hook"].ShouldNotBeNull();
    }

    [Fact]
    public async Task an_unmatched_delivery_starts_nothing()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Requested.Clear();
        var client = factory.CreateClient();
        var ruleId = Guid.NewGuid();
        var repo = $"unmatched-{ruleId:N}";
        (
            await Post(
                client,
                "/create-webhook-rule",
                RuleBody(ruleId, "push", Guid.NewGuid(), owner: "acme", repo: repo, payloadField: "payload")
            )
        ).ShouldBe(HttpStatusCode.NoContent);

        var body = PushPayload("acme", repo, "zzz");
        var response = await Hook(client, body, "issues", Sign(body, Secret), $"delivery-{ruleId:N}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory
            .Bus.Requested.OfType<CreateAttachedWorkItemApi.Command>()
            .Where(command => command.WorkItemId == WorkItemId($"delivery-{ruleId:N}", ruleId))
            .ShouldBeEmpty();
        factory
            .Bus.Requested.OfType<CreateAttachedDelegateWorkItemApi.Command>()
            .Where(command => command.WorkItemId == WorkItemId($"delivery-{ruleId:N}", ruleId))
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task a_repo_filter_does_not_match_a_delivery_without_a_repository()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Requested.Clear();
        var client = factory.CreateClient();
        var ruleId = Guid.NewGuid();
        (
            await Post(
                client,
                "/create-webhook-rule",
                RuleBody(ruleId, "check_run", Guid.NewGuid(), repo: $"missing-{ruleId:N}", payloadField: "payload")
            )
        ).ShouldBe(HttpStatusCode.NoContent);

        var body = """{"action":"created"}""";
        var response = await Hook(client, body, "check_run", Sign(body, Secret), $"delivery-{ruleId:N}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory
            .Bus.Requested.OfType<CreateAttachedWorkItemApi.Command>()
            .Where(command => command.WorkItemId == WorkItemId($"delivery-{ruleId:N}", ruleId))
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task a_duplicate_delivery_requests_the_same_work_item_id()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Requested.Clear();
        var client = factory.CreateClient();
        var ruleId = Guid.NewGuid();
        var workflowId = Guid.NewGuid();
        var repo = $"retry-{ruleId:N}";
        (
            await Post(
                client,
                "/create-webhook-rule",
                RuleBody(ruleId, "push", workflowId, owner: "acme", repo: repo, payloadField: "payload")
            )
        ).ShouldBe(HttpStatusCode.NoContent);

        var body = PushPayload("acme", repo, "retry");
        var delivery = $"delivery-{ruleId:N}";
        (await Hook(client, body, "push", Sign(body, Secret), delivery)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Hook(client, body, "push", Sign(body, Secret), delivery)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var started = factory
            .Bus.Requested.OfType<CreateAttachedWorkItemApi.Command>()
            .Where(command => command.WorkflowId == workflowId)
            .ToList();
        started.Count.ShouldBe(2);
        started[0].WorkItemId.ShouldBe(started[1].WorkItemId);
        started[0].WorkItemId.ShouldBe(WorkItemId(delivery, ruleId));
    }

    [Fact]
    public async Task an_action_filter_starts_only_matching_pull_request_actions()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Requested.Clear();
        var client = factory.CreateClient();
        var ruleId = Guid.NewGuid();
        var workflowId = Guid.NewGuid();
        var repo = $"actions-{ruleId:N}";
        (
            await Post(
                client,
                "/create-webhook-rule",
                RuleBody(
                    ruleId,
                    "pull_request",
                    workflowId,
                    owner: "acme",
                    repo: repo,
                    payloadField: "payload",
                    actions: ["Opened", "synchronize"]
                )
            )
        ).ShouldBe(HttpStatusCode.NoContent);

        var loaded = await Query<RuleResponse>(client, $"/get-webhook-rule/{ruleId}");
        loaded.Actions.ShouldBe(["opened", "synchronize"]);

        var opened = PullPayload("acme", repo, "opened");
        (
            await Hook(client, opened, "pull_request", Sign(opened, Secret), $"delivery-open-{ruleId:N}")
        ).StatusCode.ShouldBe(HttpStatusCode.OK);
        factory
            .Bus.Requested.OfType<CreateAttachedWorkItemApi.Command>()
            .Where(command => command.WorkflowId == workflowId)
            .ShouldHaveSingleItem();

        factory.Bus.Requested.Clear();
        var labeled = PullPayload("acme", repo, "labeled");
        (
            await Hook(client, labeled, "pull_request", Sign(labeled, Secret), $"delivery-label-{ruleId:N}")
        ).StatusCode.ShouldBe(HttpStatusCode.OK);
        factory
            .Bus.Requested.OfType<CreateAttachedWorkItemApi.Command>()
            .Where(command => command.WorkflowId == workflowId)
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task a_matching_pull_request_still_wakes_armed_nodes()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Published.Clear();
        factory.Bus.Requested.Clear();
        var workItemId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var repo = $"wake-{workItemId:N}";
        await using (var session = factory.Services.GetRequiredService<IDocumentStore>().LightweightSession())
        {
            await GitHub::Orchestraion.GitHub.Handlers.ArmNodeWakeHandler.Handle(
                new Orchestraion.Wake.Contracts.ArmNodeWake
                {
                    WorkItemId = workItemId,
                    NodeId = nodeId,
                    Source = "github",
                    Match = new JsonObject
                    {
                        ["owner"] = "acme",
                        ["repo"] = repo,
                        ["pullNumber"] = 9,
                    },
                },
                session
            );
        }

        var client = factory.CreateClient();
        var body =
            "{\"repository\":{\"name\":\"" + repo + "\",\"owner\":{\"login\":\"acme\"}},\"pull_request\":{\"number\":9}}";
        var response = await Hook(client, body, "pull_request", Sign(body, Secret), "delivery-wake");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory.Bus.Published.OfType<GitHubWebhookReceived>().ShouldHaveSingleItem().PullNumber.ShouldBe(9);
        factory.Bus.Published.OfType<WakeNode>().ShouldHaveSingleItem().NodeId.ShouldBe(nodeId);
    }

    static object RuleBody(
        Guid id,
        string eventName,
        Guid workflowId,
        string? owner = null,
        string? repo = null,
        string targetKind = "workflow",
        object? data = null,
        string payloadField = "payload",
        string[]? actions = null
    ) =>
        new
        {
            id,
            @event = eventName,
            owner,
            repo,
            targetKind,
            workflowId,
            data = data ?? new { },
            payloadField,
            actions,
        };

    static Guid WorkItemId(string deliveryId, Guid ruleId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{deliveryId}:{ruleId:D}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    static string PushPayload(string owner, string repo, string after) =>
        "{\"after\":\"" + after + "\",\"repository\":{\"name\":\"" + repo + "\",\"owner\":{\"login\":\"" + owner + "\"}}}";

    static string RepoPayload(string owner, string repo) =>
        "{\"repository\":{\"name\":\"" + repo + "\",\"owner\":{\"login\":\"" + owner + "\"}}}";

    static string PullPayload(string owner, string repo, string action) =>
        "{\"action\":\""
        + action
        + "\",\"repository\":{\"name\":\""
        + repo
        + "\",\"owner\":{\"login\":\""
        + owner
        + "\"}},\"pull_request\":{\"number\":3}}";

    static string Sign(string body, string secret)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body));
        return "sha256=" + Convert.ToHexString(hash).ToLowerInvariant();
    }

    static async Task<HttpStatusCode> Post(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        return response.StatusCode;
    }

    static async Task<HttpResponseMessage> QueryRaw(HttpClient client, string path)
    {
        var request = new HttpRequestMessage(new HttpMethod("QUERY"), path)
        {
            Content = JsonContent.Create(new { }),
        };
        return await client.SendAsync(request);
    }

    static async Task<T> Query<T>(HttpClient client, string path)
    {
        var response = await QueryRaw(client, path);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return (await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions))!;
    }

    static async Task<HttpResponseMessage> Hook(
        HttpClient client,
        string body,
        string eventName,
        string signature,
        string delivery
    )
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/hooks/github")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("X-Hub-Signature-256", signature);
        request.Headers.TryAddWithoutValidation("X-GitHub-Event", eventName);
        request.Headers.TryAddWithoutValidation("X-GitHub-Delivery", delivery);
        return await client.SendAsync(request);
    }

    sealed class ListResponse
    {
        public List<RuleResponse> Items { get; set; } = [];
    }

    sealed class RuleResponse
    {
        public Guid Id { get; set; }
        public string Event { get; set; } = "";
        public string? Owner { get; set; }
        public string? Repo { get; set; }
        public string TargetKind { get; set; } = "";
        public Guid WorkflowId { get; set; }
        public JsonObject Data { get; set; } = [];
        public string PayloadField { get; set; } = "";
        public List<string> Actions { get; set; } = [];
    }

    sealed class Problem
    {
        public string Detail { get; set; } = "";
    }
}
