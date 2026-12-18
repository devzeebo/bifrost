extern alias Orchestrator;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bifrost.MessageBus;
using Bifrost.Orchestrator.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Wolverine;
using DeclareWorkerOffline = Orchestrator::Bifrost.WorkerNodes.DeclareWorkerOffline;

namespace Bifrost.Tests.Api;

/// <summary>
/// Hiding tracked work items is allowed for terminal succeeded/failed items only;
/// hidden items disappear from the terminal list.
/// </summary>
[Collection("orchestrator-dispatch-manual")]
public class HideTrackedWorkItemTests
{
    readonly OrchestratorApiFactory _factory;
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public HideTrackedWorkItemTests(OrchestratorApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task hide_tracked_failed_item_is_dismissed()
    {
        var client = _factory.CreateClient();
        var (id, _) = await FailedTrackedWorkItem(client);

        (
            await Post(
                client,
                "/hide-tracked-work-item",
                new
                {
                    id,
                    actor = "orchestrator-ui",
                    reason = "dismissed from board",
                    expected = new { status = TrackedWorkItemStatuses.Failed },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await WaitFor(
            async () => (await ListTerminal(client)).Items.All(i => i.Id != id),
            "failed item hidden from terminal list"
        );
    }

    [Fact]
    public async Task hide_tracked_succeeded_item_is_still_dismissed()
    {
        var client = _factory.CreateClient();
        var (id, _) = await SucceededTrackedWorkItem(client);

        (
            await Post(
                client,
                "/hide-tracked-work-item",
                new
                {
                    id,
                    actor = "orchestrator-ui",
                    reason = "dismissed from board",
                    expected = new { status = TrackedWorkItemStatuses.Succeeded },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await WaitFor(
            async () => (await ListTerminal(client)).Items.All(i => i.Id != id),
            "succeeded item hidden from terminal list"
        );
    }

    [Fact]
    public async Task hide_tracked_rejects_non_terminal_status()
    {
        var client = _factory.CreateClient();
        var pendingId = Guid.NewGuid();
        var canceledId = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(pendingId);
        _factory.WorkItemLedger.Seed(canceledId);

        (await Post(client, "/create-tracked-work-item", Body(pendingId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Post(client, "/create-tracked-work-item", Body(canceledId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(
                client,
                "/cancel-tracked-work-item",
                new { id = canceledId, actor = "alice", reason = "stop" }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var pendingHide = await Post(
            client,
            "/hide-tracked-work-item",
            new { id = pendingId, actor = "orchestrator-ui", reason = "hide" }
        );
        pendingHide.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var canceledHide = await Post(
            client,
            "/hide-tracked-work-item",
            new { id = canceledId, actor = "orchestrator-ui", reason = "hide" }
        );
        canceledHide.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task hide_tracked_failed_item_rejects_stale_expected_status()
    {
        var client = _factory.CreateClient();
        var (id, _) = await FailedTrackedWorkItem(client);

        var response = await Post(
            client,
            "/hide-tracked-work-item",
            new
            {
                id,
                actor = "orchestrator-ui",
                reason = "hide",
                expected = new { status = TrackedWorkItemStatuses.Succeeded },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync())
            .ShouldContain("no longer matches the expected state");
    }

    async Task<(Guid Id, Guid RunId)> FailedTrackedWorkItem(HttpClient client)
    {
        var workerId = await RegisterWorker();
        var id = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id);

        (await Post(client, "/create-tracked-work-item", Body(id, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(client, "/claim-tracked-work-item", Body(id, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await WaitFor(
            async () => (await ListRuns(client, id)).Count == 1,
            "run born for failed item"
        );
        var runId = (await ListRuns(client, id)).Single().Id;
        (
            await Post(
                client,
                "/fail-tracked-work-item",
                new
                {
                    id,
                    runId,
                    actor = WorkItemLifecycleActors.Orchestrator,
                    reason = "boom",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await WaitFor(
            async () => (await Get(client, id)).Status == TrackedWorkItemStatuses.Failed,
            "item failed"
        );
        return (id, runId);
    }

    async Task<(Guid Id, Guid RunId)> SucceededTrackedWorkItem(HttpClient client)
    {
        var workerId = await RegisterWorker();
        var id = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id);

        (await Post(client, "/create-tracked-work-item", Body(id, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(client, "/claim-tracked-work-item", Body(id, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await WaitFor(
            async () => (await ListRuns(client, id)).Count == 1,
            "run born for succeeded item"
        );
        var runId = (await ListRuns(client, id)).Single().Id;
        (
            await Post(
                client,
                "/succeed-tracked-work-item",
                new
                {
                    id,
                    runId,
                    actor = WorkItemLifecycleActors.ForWorker(workerId),
                    reason = "done",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await WaitFor(
            async () => (await Get(client, id)).Status == TrackedWorkItemStatuses.Succeeded,
            "item succeeded"
        );
        return (id, runId);
    }

    /// <summary>
    /// Registers a worker then takes it offline so create stays pending for manual claim tests.
    /// Claim still accepts a registered (offline) worker.
    /// </summary>
    async Task<Guid> RegisterWorker()
    {
        var id = Guid.NewGuid();
        var client = _factory.CreateClient();
        await _factory
            .Services.GetRequiredService<IBifrostBus>()
            .Publish(new WorkerNodeRegistered.Command { Id = id });
        await WaitFor(
            async () =>
            {
                var nodes = await ListWorkers(client);
                return nodes.Any(n => n.Id == id && n.IsOnline);
            },
            "worker registered online"
        );
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<IMessageBus>()
                .InvokeAsync(new DeclareWorkerOffline { WorkerId = id });
        }
        await WaitFor(
            async () =>
            {
                var nodes = await ListWorkers(client);
                return nodes.Any(n => n.Id == id && !n.IsOnline);
            },
            "worker declared offline"
        );
        return id;
    }

    static async Task<List<WorkerNodeDto>> ListWorkers(HttpClient client)
    {
        var request = new HttpRequestMessage(new HttpMethod("QUERY"), "/list-worker-nodes")
        {
            Content = JsonContent.Create(new { }),
        };
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (
            await response.Content.ReadFromJsonAsync<List<WorkerNodeDto>>(JsonOptions)
        )!;
    }

    sealed record WorkerNodeDto(
        Guid Id,
        bool IsAvailable,
        bool IsOnline,
        DateTimeOffset? LastHeartbeatAt
    );

    static async Task WaitFor(Func<Task<bool>> condition, string label)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"Timed out waiting for {label}.");
    }

    static object Body(Guid id, string reason, Guid? workerId = null) =>
        workerId is { } worker
            ? new
            {
                id,
                workerId = worker,
                actor = WorkItemLifecycleActors.Orchestrator,
                reason,
            }
            : new
            {
                id,
                actor = WorkItemLifecycleActors.Orchestrator,
                reason,
            };

    static async Task<HttpResponseMessage> Post(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.BadRequest)
        {
            var content = await response.Content.ReadAsStringAsync();
            throw new Exception($"{(int)response.StatusCode} {path}: {content}");
        }

        return response;
    }

    static async Task<GetTrackedWorkItemApi.Response> Get(HttpClient client, Guid id)
    {
        var request = new HttpRequestMessage(
            new HttpMethod("QUERY"),
            $"/get-tracked-work-item/{id}"
        )
        {
            Content = JsonContent.Create(new { }),
        };
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<GetTrackedWorkItemApi.Response>(
            JsonOptions
        ))!;
    }

    static async Task<ListTerminalTrackedWorkItemsApi.Response> ListTerminal(HttpClient client)
    {
        var request = new HttpRequestMessage(
            new HttpMethod("QUERY"),
            "/list-terminal-tracked-work-items"
        )
        {
            Content = JsonContent.Create(new { }),
        };
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (
            await response.Content.ReadFromJsonAsync<ListTerminalTrackedWorkItemsApi.Response>(
                JsonOptions
            )
        )!;
    }

    static async Task<List<ListRunsForWorkItemApi.Response.Item>> ListRuns(
        HttpClient client,
        Guid workItemId
    )
    {
        var request = new HttpRequestMessage(new HttpMethod("QUERY"), "/list-runs-for-work-item")
        {
            Content = JsonContent.Create(new { workItemId }),
        };
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var body = (
            await response.Content.ReadFromJsonAsync<ListRunsForWorkItemApi.Response>(JsonOptions)
        )!;
        return body.Items.ToList();
    }
}
