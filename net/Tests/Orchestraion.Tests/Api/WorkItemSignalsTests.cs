using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Workflows.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Orchestraion.Tests.Api;

/// <summary>Execution-domain signals (gates, titles, steps) folded into the operator board queries.</summary>
[Collection("orchestrator-dispatch-manual")]
public class WorkItemSignalsTests
{
    readonly OrchestratorApiFactory _factory;
    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    static readonly DateTimeOffset StoppedAt = DateTimeOffset.Parse("2026-12-22T12:00:00Z");

    public WorkItemSignalsTests(OrchestratorApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task a_gate_stop_shows_on_the_active_item_until_cleared()
    {
        var client = _factory.CreateClient();
        var id = await Executing(client);
        var gateId = Guid.NewGuid();

        await Publish(Stopped(id, gateId, "Approve plan"));
        await Publish(Stopped(id, gateId, "Approve plan"));

        var gate = (await Active(client, id)).WaitingGates.ShouldHaveSingleItem();
        gate.WorkItemId.ShouldBe(id);
        gate.GateNodeId.ShouldBe(gateId);
        gate.GateName.ShouldBe("Approve plan");
        gate.StoppedAt.ShouldBe(StoppedAt);

        await Publish(new WorkItemGateCleared { WorkItemId = id, GateNodeId = gateId });

        (await Active(client, id)).WaitingGates.ShouldBeEmpty();
    }

    [Fact]
    public async Task a_gated_child_rolls_up_onto_its_root_with_the_child_title()
    {
        var client = _factory.CreateClient();
        var rootId = await Executing(client);
        var childId = await Executing(
            client,
            new JsonObject { [WorkItemInputDefaults.MetadataParentWorkItemIdKey] = rootId.ToString("D") }
        );
        var gateId = Guid.NewGuid();

        await Publish(new WorkItemDescribed { WorkItemId = childId, Title = "Plan Gate Implement" });
        await Publish(Stopped(childId, gateId, "Gate"));

        var active = await ListActive(client);
        active.Items.ShouldNotContain(i => i.Id == childId);
        var gate = active.Items.Single(i => i.Id == rootId).WaitingGates.ShouldHaveSingleItem();
        gate.WorkItemId.ShouldBe(childId);
        gate.WorkItemTitle.ShouldBe("Plan Gate Implement");
        gate.GateName.ShouldBe("Gate");
    }

    [Fact]
    public async Task description_and_progress_show_on_the_active_item()
    {
        var client = _factory.CreateClient();
        var id = await Executing(client);

        await Publish(new WorkItemDescribed { WorkItemId = id, Title = "Clone, Implement, and PR", Subtitle = "Hide all" });
        await Publish(new WorkItemProgressed { WorkItemId = id, StepIndex = 2, StepName = "Implement" });

        var item = await Active(client, id);
        item.Title.ShouldBe("Clone, Implement, and PR");
        item.Subtitle.ShouldBe("Hide all");
        item.CurrentStep.ShouldBe(new TrackedWorkItemStep { Index = 2, Name = "Implement" });
        item.StatusChangedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task ending_an_item_drops_its_gates_and_ignores_later_stops()
    {
        var client = _factory.CreateClient();
        var id = await Executing(client);
        await Publish(new WorkItemDescribed { WorkItemId = id, Title = "Implement" });
        await Publish(Stopped(id, Guid.NewGuid(), "Gate"));

        (
            await Post(
                client,
                "/fail-executing-tracked-work-item",
                new
                {
                    id,
                    actor = WorkItemLifecycleActors.Orchestrator,
                    reason = "boom",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await Publish(Stopped(id, Guid.NewGuid(), "Late gate"));

        (await ListActive(client)).Items.ShouldNotContain(i => i.Id == id);
        var terminal = (await ListTerminal(client)).Items.Single(i => i.Id == id);
        terminal.Title.ShouldBe("Implement");
        terminal.StatusChangedAt.ShouldBe(terminal.CompletedAt);
    }

    async Task<Guid> Executing(HttpClient client, JsonObject? metadata = null)
    {
        var id = Guid.NewGuid();
        _factory.WorkItemLedger.Seed(id, metadata: metadata);
        (
            await Post(
                client,
                "/create-tracked-work-item",
                new
                {
                    id,
                    actor = WorkItemLifecycleActors.Orchestrator,
                    reason = "accept",
                    scheduleDispatch = false,
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(
                client,
                "/begin-executing-tracked-work-item",
                new
                {
                    id,
                    actor = WorkItemLifecycleActors.Orchestrator,
                    reason = "workflow",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return id;
    }

    static WorkItemStoppedAtGate Stopped(Guid id, Guid gateId, string name) =>
        new()
        {
            WorkItemId = id,
            GateNodeId = gateId,
            GateName = name,
            StoppedAt = StoppedAt,
        };

    Task Publish<TEvent>(TEvent message)
        where TEvent : class => _factory.Services.GetRequiredService<IOrchestraionBus>().Publish(message);

    static async Task<ListActiveTrackedWorkItemsApi.Item> Active(HttpClient client, Guid id) =>
        (await ListActive(client)).Items.Single(i => i.Id == id);

    static async Task<HttpResponseMessage> Post(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        if (!response.IsSuccessStatusCode)
        {
            var content = await response.Content.ReadAsStringAsync();
            throw new Exception($"{(int)response.StatusCode} {path}: {content}");
        }

        return response;
    }

    static Task<ListActiveTrackedWorkItemsApi.Response> ListActive(HttpClient client) =>
        Query<ListActiveTrackedWorkItemsApi.Response>(client, "/list-active-tracked-work-items");

    static Task<ListTerminalTrackedWorkItemsApi.Response> ListTerminal(HttpClient client) =>
        Query<ListTerminalTrackedWorkItemsApi.Response>(client, "/list-terminal-tracked-work-items");

    static async Task<T> Query<T>(HttpClient client, string path)
    {
        var request = new HttpRequestMessage(new HttpMethod("QUERY"), path)
        {
            Content = JsonContent.Create(new { }),
        };
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions))!;
    }
}
