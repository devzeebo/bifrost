extern alias GitHub;

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Orchestraion.GitHub.Contracts;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Wake.Contracts;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ArmNodeWakeHandler = GitHub::Orchestraion.GitHub.Handlers.ArmNodeWakeHandler;
using ArmedNodeWake = GitHub::Orchestraion.GitHub.Documents.ArmedNodeWake;
using TrackedWorkItemTerminalHandler = GitHub::Orchestraion.GitHub.Handlers.TrackedWorkItemTerminalHandler;
using WorkItemGateClearedHandler = GitHub::Orchestraion.GitHub.Handlers.WorkItemGateClearedHandler;

namespace Orchestraion.Tests.Api;

[Collection("github-api")]
public class GitHubWebhookTests(GitHubApiFactory factory)
{
    const string Secret = "hook-secret";

    [Fact]
    public async Task a_bad_signature_is_rejected()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Published.Clear();
        var client = factory.CreateClient();
        var body = Payload("acme", "orchestraion", 7);

        var response = await Post(client, body, "pull_request", "sha256=deadbeef");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        factory.Bus.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task ping_is_accepted_and_publishes_nothing()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Published.Clear();
        var client = factory.CreateClient();
        var body = """{"zen":"ok"}""";

        var response = await Post(client, body, "ping", Sign(body, Secret));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory.Bus.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task rearming_the_same_node_replaces_the_previous_match()
    {
        var workItemId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        await Arm(workItemId, nodeId, "acme", "old", 1);
        await Arm(workItemId, nodeId, "acme", "orchestraion", 7);

        await using var session = factory.Services.GetRequiredService<IDocumentStore>().QuerySession();
        var stored = await session.LoadAsync<ArmedNodeWake>(ArmedNodeWake.Identity(workItemId, nodeId));
        stored.ShouldNotBeNull();
        stored.Repo.ShouldBe("orchestraion");
        stored.PullNumber.ShouldBe(7);
        (await session.Query<ArmedNodeWake>().Where(a => a.WorkItemId == workItemId).ToListAsync())
            .Count.ShouldBe(1);
    }

    [Fact]
    public async Task a_matching_webhook_publishes_the_delivery_and_wakes_armed_nodes()
    {
        factory.Bus.WebhookSecret = Secret;
        factory.Bus.Published.Clear();
        var workItemId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var repo = $"orchestraion-{workItemId:N}";
        const int pullNumber = 17;
        await Arm(workItemId, nodeId, "acme", repo, pullNumber);
        var client = factory.CreateClient();
        var body = Payload("acme", repo, pullNumber);

        var response = await Post(client, body, "pull_request_review", Sign(body, Secret), "delivery-1");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var received = factory.Bus.Published.OfType<GitHubWebhookReceived>().ShouldHaveSingleItem();
        received.Event.ShouldBe("pull_request_review");
        received.DeliveryId.ShouldBe("delivery-1");
        received.Owner.ShouldBe("acme");
        received.Repo.ShouldBe(repo);
        received.PullNumber.ShouldBe(pullNumber);
        var wake = factory.Bus.Published.OfType<WakeNode>().ShouldHaveSingleItem();
        wake.WorkItemId.ShouldBe(workItemId);
        wake.NodeId.ShouldBe(nodeId);
    }

    [Fact]
    public async Task clearing_a_gate_drops_its_arm()
    {
        var workItemId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        await Arm(workItemId, nodeId, "acme", "orchestraion", 7);

        await using (var session = factory.Services.GetRequiredService<IDocumentStore>().LightweightSession())
        {
            await WorkItemGateClearedHandler.Handle(
                new WorkItemGateCleared { WorkItemId = workItemId, GateNodeId = nodeId },
                session
            );
        }

        await using var query = factory.Services.GetRequiredService<IDocumentStore>().QuerySession();
        (await query.LoadAsync<ArmedNodeWake>(ArmedNodeWake.Identity(workItemId, nodeId))).ShouldBeNull();
    }

    [Fact]
    public async Task a_terminal_work_item_drops_its_remaining_arms()
    {
        var workItemId = Guid.NewGuid();
        await Arm(workItemId, Guid.NewGuid(), "acme", "orchestraion", 7);
        await Arm(workItemId, Guid.NewGuid(), "acme", "orchestraion", 8);

        await using (var session = factory.Services.GetRequiredService<IDocumentStore>().LightweightSession())
        {
            await TrackedWorkItemTerminalHandler.Handle(
                new TrackedWorkItemTerminal
                {
                    WorkItemId = workItemId,
                    Status = "succeeded",
                    Reason = "done",
                },
                session
            );
        }

        await using var query = factory.Services.GetRequiredService<IDocumentStore>().QuerySession();
        (await query.Query<ArmedNodeWake>().Where(a => a.WorkItemId == workItemId).ToListAsync())
            .ShouldBeEmpty();
    }

    async Task Arm(Guid workItemId, Guid nodeId, string owner, string repo, int pullNumber)
    {
        await using var session = factory.Services.GetRequiredService<IDocumentStore>().LightweightSession();
        await ArmNodeWakeHandler.Handle(
            new ArmNodeWake
            {
                WorkItemId = workItemId,
                NodeId = nodeId,
                Source = "github",
                Match = new JsonObject
                {
                    ["owner"] = owner,
                    ["repo"] = repo,
                    ["pullNumber"] = pullNumber,
                },
            },
            session
        );
    }

    static string Payload(string owner, string repo, int number) =>
        $$$"""
        {"repository":{"name":"{{{repo}}}","owner":{"login":"{{{owner}}}"}},"pull_request":{"number":{{{number}}}}}
        """;

    static string Sign(string body, string secret)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body));
        return "sha256=" + Convert.ToHexString(hash).ToLowerInvariant();
    }

    static async Task<HttpResponseMessage> Post(
        HttpClient client,
        string body,
        string eventName,
        string signature,
        string delivery = "delivery"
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
}
