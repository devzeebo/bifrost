extern alias Orchestrator;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Workflows.Contracts;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Wolverine;
using DeclareWorkerOffline = Orchestrator::Orchestraion.WorkerNodes.DeclareWorkerOffline;
using DeliverClaimedWork = Orchestrator::Orchestraion.TrackedWorkItems.Dispatch.DeliverClaimedWork;
using TrackedWorkItemClaimed = Orchestrator::Orchestraion.TrackedWorkItems.Events.TrackedWorkItemClaimed;
using TrackedWorkItemModel = Orchestrator::Orchestraion.TrackedWorkItems.Projections.TrackedWorkItemView.Model;

namespace Orchestraion.Tests.Api;

[CollectionDefinition("orchestrator-dispatch-manual")]
public sealed class OrchestratorDispatchManualCollection
    : ICollectionFixture<OrchestratorApiFactory>;

/// <summary>
/// Manual claim/handoff coverage with no online workers, so create stays pending.
/// </summary>
[Collection("orchestrator-dispatch-manual")]
public class WorkItemDispatchTests
{
    readonly OrchestratorApiFactory _factory;
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public WorkItemDispatchTests(OrchestratorApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task concurrent_claims_leave_exactly_one_holder()
    {
        var client = _factory.CreateClient();
        var id = Guid.NewGuid();
        var first = await RegisterWorker();
        var second = await RegisterWorker();
        _factory.WorkItemLedger.Seed(id);

        (await Post(client, "/create-tracked-work-item", Body(id, "accept"))).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        (await Get(client, id)).Status.ShouldBe(TrackedWorkItemStatuses.Pending);

        var a = Post(client, "/claim-tracked-work-item", Body(id, "race-a", first));
        var b = Post(client, "/claim-tracked-work-item", Body(id, "race-b", second));
        var results = await Task.WhenAll(a, b);

        results.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        results.Count(r => r.StatusCode == HttpStatusCode.BadRequest).ShouldBe(1);

        var item = await Get(client, id);
        item.Status.ShouldBe(TrackedWorkItemStatuses.Claimed);
        item.HolderId.ShouldBeOneOf(first, second);

        await WaitFor(
            async () => (await ListRuns(client, id)).Count == 1,
            "run born for winner"
        );
    }

    [Fact]
    public async Task pending_query_lists_pending_and_excludes_claimed()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var pendingId = Guid.NewGuid();
        var claimedId = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(pendingId);
        _factory.WorkItemLedger.Seed(claimedId);

        (await Post(client, "/create-tracked-work-item", Body(pendingId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Post(client, "/create-tracked-work-item", Body(claimedId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(client, "/claim-tracked-work-item", Body(claimedId, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var pending = await ListPending(client);
        pending.Items.ShouldContain(i => i.Id == pendingId);
        pending.Items.ShouldNotContain(i => i.Id == claimedId);
        pending.Items.Single(i => i.Id == pendingId).Status.ShouldBe(TrackedWorkItemStatuses.Pending);
        pending.Items.Single(i => i.Id == pendingId).HolderId.ShouldBeNull();
    }

    [Fact]
    public async Task active_query_lists_claimed_executing_and_excludes_pending()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var pendingId = Guid.NewGuid();
        var claimedId = Guid.NewGuid();
        var executingId = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(pendingId);
        _factory.WorkItemLedger.Seed(claimedId);
        _factory.WorkItemLedger.Seed(executingId);

        (await Post(client, "/create-tracked-work-item", Body(pendingId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Post(client, "/create-tracked-work-item", Body(claimedId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Post(client, "/create-tracked-work-item", Body(executingId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(client, "/claim-tracked-work-item", Body(claimedId, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(
                client,
                "/begin-executing-tracked-work-item",
                new
                {
                    id = executingId,
                    actor = WorkItemLifecycleActors.Orchestrator,
                    reason = "workflow",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await Get(client, executingId)).Status.ShouldBe(TrackedWorkItemStatuses.Executing);

        var active = await ListActive(client);
        active.Items.ShouldContain(i => i.Id == claimedId);
        active.Items.ShouldContain(i => i.Id == executingId);
        active.Items.ShouldNotContain(i => i.Id == pendingId);
        active.Items.Single(i => i.Id == claimedId).Status.ShouldBe(TrackedWorkItemStatuses.Claimed);
        active.Items.Single(i => i.Id == claimedId).HolderId.ShouldBe(workerId);
        var executing = active.Items.Single(i => i.Id == executingId);
        executing.Status.ShouldBe(TrackedWorkItemStatuses.Executing);
        executing.HolderId.ShouldBeNull();
    }

    [Fact]
    public async Task terminal_query_lists_canceled_and_excludes_pending()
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
                new
                {
                    id = canceledId,
                    actor = "alice",
                    reason = "stop",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await Get(client, canceledId)).Status.ShouldBe(TrackedWorkItemStatuses.Canceled);

        var terminal = await ListTerminal(client);
        terminal.Items.ShouldContain(i => i.Id == canceledId);
        terminal.Items.ShouldNotContain(i => i.Id == pendingId);
        var canceled = terminal.Items.Single(i => i.Id == canceledId);
        canceled.Status.ShouldBe(TrackedWorkItemStatuses.Canceled);
        canceled.HolderId.ShouldBeNull();
        canceled.CompletedAt.ShouldNotBeNull();

        var pending = await ListPending(client);
        pending.Items.ShouldContain(i => i.Id == pendingId);
        pending.Items.ShouldNotContain(i => i.Id == canceledId);
    }

    [Fact]
    public async Task board_queries_exclude_node_execution_children()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var rootId = Guid.NewGuid();
        var childPendingId = Guid.NewGuid();
        var childClaimedId = Guid.NewGuid();
        var childCanceledId = Guid.NewGuid();
        var standaloneId = Guid.NewGuid();
        var childMetadata = new JsonObject
        {
            [WorkItemInputDefaults.MetadataRootWorkItemIdKey] = rootId.ToString("D"),
        };

        _factory.WorkItemLedger.Seed(standaloneId);
        _factory.WorkItemLedger.Seed(childPendingId, metadata: childMetadata);
        _factory.WorkItemLedger.Seed(childClaimedId, metadata: childMetadata);
        _factory.WorkItemLedger.Seed(childCanceledId, metadata: childMetadata);

        (await Post(client, "/create-tracked-work-item", Body(standaloneId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Post(client, "/create-tracked-work-item", Body(childPendingId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Post(client, "/create-tracked-work-item", Body(childClaimedId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Post(client, "/create-tracked-work-item", Body(childCanceledId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(client, "/claim-tracked-work-item", Body(childClaimedId, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(
                client,
                "/cancel-tracked-work-item",
                new
                {
                    id = childCanceledId,
                    actor = "alice",
                    reason = "stop",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using var session = _factory
            .Services.GetRequiredService<IDocumentStore>()
            .LightweightSession();
        var childProjected = await session.LoadAsync<TrackedWorkItemModel>(childPendingId);
        childProjected.ShouldNotBeNull();
        childProjected!.RootWorkItemId.ShouldBe(rootId);
        var standaloneProjected = await session.LoadAsync<TrackedWorkItemModel>(standaloneId);
        standaloneProjected.ShouldNotBeNull();
        standaloneProjected!.RootWorkItemId.ShouldBeNull();

        var pending = await ListPending(client);
        pending.Items.ShouldContain(i => i.Id == standaloneId);
        pending.Items.ShouldNotContain(i => i.Id == childPendingId);

        var active = await ListActive(client);
        active.Items.ShouldNotContain(i => i.Id == childClaimedId);

        var terminal = await ListTerminal(client);
        terminal.Items.ShouldNotContain(i => i.Id == childCanceledId);
    }

    [Fact]
    public async Task holder_query_lists_claimed_and_running_and_clears_on_release()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var claimedId = Guid.NewGuid();
        var runningId = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(claimedId);
        _factory.WorkItemLedger.Seed(runningId);

        (await Post(client, "/create-tracked-work-item", Body(claimedId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Post(client, "/create-tracked-work-item", Body(runningId, "accept")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(client, "/claim-tracked-work-item", Body(claimedId, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(client, "/claim-tracked-work-item", Body(runningId, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await WaitFor(
            async () => (await ListRuns(client, runningId)).Count == 1,
            "run for running item"
        );
        var runningRunId = (await ListRuns(client, runningId)).Single().Id;
        (
            await Post(
                client,
                "/start-tracked-work-item",
                new
                {
                    id = runningId,
                    runId = runningRunId,
                    actor = WorkItemLifecycleActors.ForWorker(workerId),
                    reason = "harness",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var held = await ListHeld(client, workerId);
        held.Items.Select(i => i.Id)
            .OrderBy(x => x)
            .ToArray()
            .ShouldBe(new[] { claimedId, runningId }.OrderBy(x => x).ToArray());
        held.Items.ShouldAllBe(i => i.HolderId == workerId);

        (
            await Post(client, "/release-tracked-work-item", Body(claimedId, "dead-worker"))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(
                client,
                "/cancel-tracked-work-item",
                new
                {
                    id = runningId,
                    actor = "alice",
                    reason = "stop",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ListHeld(client, workerId)).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task cancel_before_handoff_skips_delivery()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var id = Guid.NewGuid();
        var runId = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id);
        _factory.ExecuteClaimedWork.Clear();

        (await Post(client, "/create-tracked-work-item", Body(id, "accept"))).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        (
            await Post(client, "/claim-tracked-work-item", Body(id, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await WaitFor(
            () => Task.FromResult(_factory.ExecuteClaimedWork.Received.Any(r => r.WorkItemId == id)),
            "initial handoff"
        );
        _factory.ExecuteClaimedWork.Clear();

        (
            await Post(
                client,
                "/cancel-tracked-work-item",
                new
                {
                    id,
                    actor = "alice",
                    reason = "stop",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<IMessageBus>()
                .InvokeAsync(
                    new DeliverClaimedWork
                    {
                        WorkItemId = id,
                        WorkerId = workerId,
                        RunId = runId,
                    }
                );
        }

        _factory.ExecuteClaimedWork.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task handoff_rethrows_while_held_then_succeeds_on_retry()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var id = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id);
        _factory.ExecuteClaimedWork.Clear();

        (await Post(client, "/create-tracked-work-item", Body(id, "accept"))).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        (
            await Post(client, "/claim-tracked-work-item", Body(id, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await WaitFor(
            () => Task.FromResult(_factory.ExecuteClaimedWork.Received.Any(r => r.WorkItemId == id)),
            "initial handoff"
        );
        var runId = _factory.ExecuteClaimedWork.Received.Single(r => r.WorkItemId == id).RunId;
        _factory.ExecuteClaimedWork.Clear();
        _factory.ExecuteClaimedWork.FailuresRemaining = 1;

        var deliver = new DeliverClaimedWork
        {
            WorkItemId = id,
            WorkerId = workerId,
            RunId = runId,
        };

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();
            await Should.ThrowAsync<BusException>(() => bus.InvokeAsync(deliver));
            _factory.ExecuteClaimedWork.FailuresRemaining.ShouldBe(0);
            _factory.ExecuteClaimedWork.Received.ShouldBeEmpty();

            await bus.InvokeAsync(deliver);
        }

        _factory.ExecuteClaimedWork.Received.ShouldHaveSingleItem().WorkItemId.ShouldBe(id);
        (await Get(client, id)).HolderId.ShouldBe(workerId);
    }

    [Fact]
    public async Task handoff_before_run_created_is_noop_until_create_run_delivers()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var id = Guid.NewGuid();
        var lateRunId = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id);
        _factory.ExecuteClaimedWork.Clear();

        (await Post(client, "/create-tracked-work-item", Body(id, "accept"))).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );

        await using (var session = _factory.Services.GetRequiredService<IDocumentStore>().LightweightSession())
        {
            session.Events.Append(
                id,
                new TrackedWorkItemClaimed
                {
                    WorkerId = workerId,
                    RunId = lateRunId,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = "dispatch",
                }
            );
            await session.SaveChangesAsync();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<IMessageBus>()
                .InvokeAsync(
                    new DeliverClaimedWork
                    {
                        WorkItemId = id,
                        WorkerId = workerId,
                        RunId = lateRunId,
                    }
                );
        }

        _factory.ExecuteClaimedWork.Received.ShouldBeEmpty();

        (
            await Post(
                client,
                "/create-run",
                new
                {
                    id = lateRunId,
                    workItemId = id,
                    actor = WorkItemLifecycleActors.Orchestrator,
                    reason = "late run",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await WaitFor(
            () => Task.FromResult(_factory.ExecuteClaimedWork.Received.Any(r => r.WorkItemId == id)),
            "create-run cascade handoff"
        );
        var delivered = _factory.ExecuteClaimedWork.Received.Single(r => r.WorkItemId == id);
        delivered.WorkerId.ShouldBe(workerId);
        delivered.RunId.ShouldBe(lateRunId);
    }

    [Fact]
    public async Task create_run_before_claim_is_noop_until_claim_delivers()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var id = Guid.NewGuid();
        var earlyRunId = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id);
        _factory.ExecuteClaimedWork.Clear();

        (await Post(client, "/create-tracked-work-item", Body(id, "accept"))).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        (
            await Post(
                client,
                "/create-run",
                new
                {
                    id = earlyRunId,
                    workItemId = id,
                    actor = WorkItemLifecycleActors.Orchestrator,
                    reason = "early run",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        _factory.ExecuteClaimedWork.Received.Where(r => r.WorkItemId == id).ShouldBeEmpty();

        await using (var session = _factory.Services.GetRequiredService<IDocumentStore>().LightweightSession())
        {
            session.Events.Append(
                id,
                new TrackedWorkItemClaimed
                {
                    WorkerId = workerId,
                    RunId = earlyRunId,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = "dispatch",
                }
            );
            await session.SaveChangesAsync();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<IMessageBus>()
                .InvokeAsync(
                    new DeliverClaimedWork
                    {
                        WorkItemId = id,
                        WorkerId = workerId,
                        RunId = earlyRunId,
                    }
                );
        }

        var delivered = _factory.ExecuteClaimedWork.Received.Single(r => r.WorkItemId == id);
        delivered.WorkerId.ShouldBe(workerId);
        delivered.RunId.ShouldBe(earlyRunId);
    }

    [Fact]
    public async Task stale_create_run_does_not_deliver_when_item_claimed_for_another_run()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var id = Guid.NewGuid();
        var staleRunId = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id);
        _factory.ExecuteClaimedWork.Clear();

        (await Post(client, "/create-tracked-work-item", Body(id, "accept"))).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        (
            await Post(client, "/claim-tracked-work-item", Body(id, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await WaitFor(
            () => Task.FromResult(_factory.ExecuteClaimedWork.Received.Any(r => r.WorkItemId == id)),
            "initial handoff"
        );
        _factory.ExecuteClaimedWork.Clear();

        (
            await Post(
                client,
                "/create-run",
                new
                {
                    id = staleRunId,
                    workItemId = id,
                    actor = WorkItemLifecycleActors.Orchestrator,
                    reason = "stale run",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<IMessageBus>()
                .InvokeAsync(
                    new DeliverClaimedWork
                    {
                        WorkItemId = id,
                        WorkerId = workerId,
                        RunId = staleRunId,
                    }
                );
        }

        _factory.ExecuteClaimedWork.Received.Where(r => r.WorkItemId == id).ShouldBeEmpty();
    }

    [Fact]
    public async Task handoff_bus_failure_drops_after_release()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var id = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id);
        _factory.ExecuteClaimedWork.Clear();

        (await Post(client, "/create-tracked-work-item", Body(id, "accept"))).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        (
            await Post(client, "/claim-tracked-work-item", Body(id, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await WaitFor(
            () => Task.FromResult(_factory.ExecuteClaimedWork.Received.Any(r => r.WorkItemId == id)),
            "initial handoff"
        );
        var runId = _factory.ExecuteClaimedWork.Received.Single(r => r.WorkItemId == id).RunId;
        _factory.ExecuteClaimedWork.Clear();
        _factory.ExecuteClaimedWork.FailuresRemaining = 1;

        (
            await Post(client, "/release-tracked-work-item", Body(id, "dead-worker"))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<IMessageBus>()
                .InvokeAsync(
                    new DeliverClaimedWork
                    {
                        WorkItemId = id,
                        WorkerId = workerId,
                        RunId = runId,
                    }
                );
        }

        _factory.ExecuteClaimedWork.Received.ShouldBeEmpty();
        _factory.ExecuteClaimedWork.FailuresRemaining.ShouldBe(1);
    }

    [Fact]
    public async Task holder_query_survives_projection_reload()
    {
        var client = _factory.CreateClient();
        var workerId = await RegisterWorker();
        var id = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id);

        (await Post(client, "/create-tracked-work-item", Body(id, "accept"))).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        (
            await Post(client, "/claim-tracked-work-item", Body(id, "dispatch", workerId))
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using var session = _factory
            .Services.GetRequiredService<IDocumentStore>()
            .LightweightSession();
        var projected = await session.LoadAsync<TrackedWorkItemModel>(id);
        projected.ShouldNotBeNull();
        projected!.HolderId.ShouldBe(workerId);

        var held = await ListHeld(client, workerId);
        held.Items.ShouldHaveSingleItem().Id.ShouldBe(id);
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
            .Services.GetRequiredService<IOrchestraionBus>()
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

    static async Task<ListTrackedWorkItemsHeldByWorkerApi.Response> ListHeld(
        HttpClient client,
        Guid workerId
    )
    {
        var request = new HttpRequestMessage(
            new HttpMethod("QUERY"),
            $"/list-tracked-work-items-held-by/{workerId}"
        )
        {
            Content = JsonContent.Create(new { }),
        };
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (
            await response.Content.ReadFromJsonAsync<ListTrackedWorkItemsHeldByWorkerApi.Response>(
                JsonOptions
            )
        )!;
    }

    static async Task<ListPendingTrackedWorkItemsApi.Response> ListPending(HttpClient client)
    {
        var request = new HttpRequestMessage(
            new HttpMethod("QUERY"),
            "/list-pending-tracked-work-items"
        )
        {
            Content = JsonContent.Create(new { }),
        };
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (
            await response.Content.ReadFromJsonAsync<ListPendingTrackedWorkItemsApi.Response>(
                JsonOptions
            )
        )!;
    }

    static async Task<ListActiveTrackedWorkItemsApi.Response> ListActive(HttpClient client)
    {
        var request = new HttpRequestMessage(
            new HttpMethod("QUERY"),
            "/list-active-tracked-work-items"
        )
        {
            Content = JsonContent.Create(new { }),
        };
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (
            await response.Content.ReadFromJsonAsync<ListActiveTrackedWorkItemsApi.Response>(
                JsonOptions
            )
        )!;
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
