extern alias Workflows;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Projects.Contracts;
using Orchestraion.Rpc;
using Orchestraion.Tests.Support;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Git;
using Orchestraion.WorkItems.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Testcontainers.PostgreSql;

namespace Orchestraion.Tests.Api;

public sealed class WorkflowApiFactory : WebApplicationFactory<Workflows::Program>, IAsyncLifetime
{
    readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16")
        .WithDatabase("orchestraion_workflows_test")
        .WithUsername("orchestraion")
        .WithPassword("orchestraion")
        .Build();

    string _connectionString = string.Empty;

    public RecordingWorkItemBus WorkItemBus { get; } = new();

    public InMemoryWorkflowGitProvider Git { get; } = new();

    async Task IAsyncLifetime.InitializeAsync()
    {
        await _postgres.StartAsync();
        _connectionString = _postgres.GetConnectionString();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Marten", _connectionString);
        builder.UseSetting("Workflows:Git:Provider", "none");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IOrchestraionBus>();
            services.RemoveAll<IRpcHost>();
            services.RemoveAll<RpcHost>();
            foreach (var descriptor in services.Where(IsRpcHostedService).ToList())
            {
                services.Remove(descriptor);
            }

            services.AddSingleton<IOrchestraionBus>(WorkItemBus);
            services.AddWorkflowGitProvider(_ => Git);
        });
    }

    static bool IsRpcHostedService(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType?.Name is "RpcHostedService";
}

public sealed class RecordingWorkItemBus : IOrchestraionBus
{
    readonly ConcurrentQueue<CreateWorkItemApi.Command> _created = new();
    readonly ConcurrentDictionary<Guid, CreateWorkItemApi.Command> _ledger = new();
    readonly ConcurrentQueue<object> _trackedCreates = new();
    readonly ConcurrentDictionary<Guid, byte> _trackedIds = new();
    readonly ConcurrentDictionary<Guid, GetRepositoryApi.Response> _repositories = new();

    public IReadOnlyList<CreateWorkItemApi.Command> Created => [.. _created];

    public IReadOnlyList<object> TrackedCreates => [.. _trackedCreates];

    public Func<CreateWorkItemApi.Command, Exception?>? OnCreate { get; set; }

    public Func<
        Orchestraion.Orchestrator.Contracts.CreateTrackedWorkItemApi.Command,
        Exception?
    >? OnCreateTracked { get; set; }

    public void Clear()
    {
        while (_created.TryDequeue(out _)) { }
        while (_trackedCreates.TryDequeue(out _)) { }
        _ledger.Clear();
        _trackedIds.Clear();
        OnCreate = null;
        OnCreateTracked = null;
    }

    public void SeedRepository(Guid id, string url, string defaultBranch = "main") =>
        _repositories[id] = new GetRepositoryApi.Response
        {
            Id = id,
            Name = url,
            Url = url,
            DefaultBranch = defaultBranch,
            ProjectIds = [],
        };

    public void SeedLedger(CreateWorkItemApi.Command command) => _ledger[command.Id] = command;

    public GetWorkItemApi.Response? GetWorkItem(Guid id) =>
        _ledger.TryGetValue(id, out var command) ? ToResponse(command) : null;

    public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<TResponse> Request<TRequest, TResponse>(
        TRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (request is GetRepositoryApi.Query getRepository)
        {
            if (!_repositories.TryGetValue(getRepository.Id, out var repository))
            {
                throw new BusException(
                    new BusError
                    {
                        Code = BusErrorCodes.NotFound,
                        Message = $"Repository {getRepository.Id} not found.",
                    }
                );
            }

            return Task.FromResult((TResponse)(object)repository);
        }

        if (request is GetWorkItemApi.Query get)
        {
            if (!_ledger.TryGetValue(get.Id, out var existing))
            {
                throw new BusException(
                    new BusError
                    {
                        Code = BusErrorCodes.NotFound,
                        Message = $"Work item {get.Id} not found.",
                    }
                );
            }

            return Task.FromResult((TResponse)(object)ToResponse(existing));
        }

        if (request is CreateWorkItemApi.Command create)
        {
            var fault = OnCreate?.Invoke(create);
            if (fault is not null)
            {
                throw fault;
            }

            _created.Enqueue(create);
            _ledger[create.Id] = create;
            return Task.FromResult((TResponse)(object)default(Unit)!);
        }

        if (
            request
            is Orchestraion.Orchestrator.Contracts.CreateTrackedWorkItemApi.Command createTracked
        )
        {
            var fault = OnCreateTracked?.Invoke(createTracked);
            if (fault is not null)
            {
                throw fault;
            }

            _trackedCreates.Enqueue(createTracked);
            _trackedIds[createTracked.Id] = 0;
            return Task.FromResult((TResponse)(object)default(Unit)!);
        }

        if (request is Orchestraion.Orchestrator.Contracts.GetTrackedWorkItemApi.Query getTracked)
        {
            if (!_trackedIds.ContainsKey(getTracked.Id))
            {
                throw new BusException(
                    new BusError
                    {
                        Code = BusErrorCodes.NotFound,
                        Message = $"Tracked work item {getTracked.Id} not found.",
                    }
                );
            }

            object response = new Orchestraion.Orchestrator.Contracts.GetTrackedWorkItemApi.Response
            {
                Id = getTracked.Id,
                Status = Orchestraion.Orchestrator.Contracts.TrackedWorkItemStatuses.Succeeded,
                HolderId = null,
            };
            return Task.FromResult((TResponse)response);
        }

        throw new NotSupportedException($"Unexpected bus request {typeof(TRequest).Name}.");
    }

    static GetWorkItemApi.Response ToResponse(CreateWorkItemApi.Command command) =>
        new()
        {
            Id = command.Id,
            Data = command.Data,
            Status = command.Status,
            Metadata = command.Metadata ?? new JsonObject(),
            Relationships = [],
            IsDeleted = false,
        };
}

[CollectionDefinition("workflows-api")]
public sealed class WorkflowApiCollection : ICollectionFixture<WorkflowApiFactory>;

[Collection("workflows-api")]
public partial class WorkflowTests
{
    readonly WorkflowApiFactory _factory;
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    static readonly object AnySchema = "unknown";
    static readonly object DocumentedStringSchema = "/** harness port value */string";
    static readonly object DocumentedInputSchema =
        "{/** incoming work item payload */payload:string}";
    static readonly object DocumentedObjectOutSchema =
        "{/** field a */a:string}";

    public WorkflowTests(WorkflowApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task create_workflow_with_nodes_round_trips_through_get_and_list()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var inputId = Guid.NewGuid();
        var outputId = Guid.NewGuid();

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "bdd workflow",
                    nodes = WithEntry(new
                        {
                            id = nodeId,
                            name = "start",
                            position = new { x = 12.5, y = 40 },
                            inputs = new[]
                            {
                                new
                                {
                                    id = inputId,
                                    name = "in",
                                    schema = DocumentedInputSchema,
                                },
                            },
                            outputs = new[]
                            {
                                new
                                {
                                    id = outputId,
                                    name = "out",
                                    schema = DocumentedObjectOutSchema,
                                },
                            },
                            definition = new { style = "harness", spec = new { identity = "agent" } },
                        }),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        got.Id.ShouldBe(workflowId);
        got.Name.ShouldBe("bdd workflow");
        got.Version.ShouldBe(1);
        got.Connections.ShouldBeEmpty();
        got.Nodes.Count.ShouldBe(2);
        got.Nodes.ShouldContain(n => n.Definition!.Style == DefinitionStyle.WorkItemInput);
        var start = got.Nodes.Single(n => n.Id == nodeId);
        start.Name.ShouldBe("start");
        start.Position.X.ShouldBe(12.5);
        start.Position.Y.ShouldBe(40);
        var definition = start.Definition;
        definition.ShouldNotBeNull();
        definition!.Style.ShouldBe("harness");
        definition.Spec.ShouldNotBeNull();
        definition.Spec!["identity"]!.GetValue<string>().ShouldBe("agent");
        start.Inputs.Single().Id.ShouldBe(inputId);
        start.Inputs.Single().Schema.ShouldBe("{/** incoming work item payload */payload:string}");
        start.Outputs.Single().Id.ShouldBe(outputId);
        start.Outputs.Single().Schema.ShouldBe("{/** field a */a:string}");

        var list = await Query<ListWorkflowsApi.Response>(client, "/list-workflows");
        list.ShouldNotBeNull();
        list.Items.ShouldContain(x => x.Id == workflowId && x.Name == "bdd workflow");
    }

    [Fact]
    public async Task create_workflow_with_compatible_connection_round_trips()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var producerId = Guid.NewGuid();
        var consumerId = Guid.NewGuid();
        var outputId = Guid.NewGuid();
        var inputId = Guid.NewGuid();
        var connectionId = Guid.NewGuid();

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "linked",
                    nodes = WithEntry(Node(
                            producerId,
                            "harness",
                            inputs: [],
                            outputs:
                            [
                                Port(
                                    outputId,
                                    "out",
                                    DocumentedObjectOutSchema
                                ),
                            ]
                        ),
                        Node(
                            consumerId,
                            "script",
                            inputs: [Port(inputId, "in", new { type = "object" })],
                            outputs: []
                        )),
                    connections = new[]
                    {
                        new
                        {
                            id = connectionId,
                            outputPortId = outputId,
                            inputPortId = inputId,
                        },
                    },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        got.Connections.Count.ShouldBe(1);
        got.Connections[0].Id.ShouldBe(connectionId);
        got.Connections[0].OutputPortId.ShouldBe(outputId);
        got.Connections[0].InputPortId.ShouldBe(inputId);
    }

    [Fact]
    public async Task create_allows_fan_out_from_one_output()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var producerId = Guid.NewGuid();
        var consumerA = Guid.NewGuid();
        var consumerB = Guid.NewGuid();
        var outputId = Guid.NewGuid();
        var inputA = Guid.NewGuid();
        var inputB = Guid.NewGuid();

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "fan-out",
                    nodes = WithEntry(Node(
                            producerId,
                            "script",
                            inputs: [],
                            outputs: [Port(outputId, "out", new { type = "string" })]
                        ),
                        Node(
                            consumerA,
                            "script",
                            inputs: [Port(inputA, "in", new { type = "string" })],
                            outputs: []
                        ),
                        Node(
                            consumerB,
                            "script",
                            inputs: [Port(inputB, "in", AnySchema)],
                            outputs: []
                        )),
                    connections = new[]
                    {
                        new
                        {
                            id = Guid.NewGuid(),
                            outputPortId = outputId,
                            inputPortId = inputA,
                        },
                        new
                        {
                            id = Guid.NewGuid(),
                            outputPortId = outputId,
                            inputPortId = inputB,
                        },
                    },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        got.Connections.Count.ShouldBe(2);
    }

    [Fact]
    public async Task save_rejects_incompatible_schemas()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "bad-types",
                    expectedVersion = 1L,
                nodes = WithEntry(Node(
                        Guid.NewGuid(),
                        "script",
                        inputs: [],
                        outputs: [Port(Guid.Parse("11111111-1111-1111-1111-111111111111"), "out", new { type = "string" })]
                    ),
                    Node(
                        Guid.NewGuid(),
                        "script",
                        inputs:
                        [
                            Port(
                                Guid.Parse("22222222-2222-2222-2222-222222222222"),
                                "in",
                                new { type = "number" }
                            ),
                        ],
                        outputs: []
                    )),
                connections = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                        inputPortId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("does not satisfy");
    }

    [Fact]
    public async Task save_rejects_unknown_port_id()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);
        var outputId = Guid.NewGuid();
        var missingInput = Guid.NewGuid();

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "missing-port",
                    expectedVersion = 1L,
                nodes = WithEntry(Node(
                        Guid.NewGuid(),
                        "script",
                        inputs: [],
                        outputs: [Port(outputId, "out", AnySchema)]
                    )),
                connections = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = outputId,
                        inputPortId = missingInput,
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain(missingInput.ToString());
        body.ShouldContain("is not an input");
    }

    [Fact]
    public async Task save_rejects_wrong_kind_port_as_output()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);
        var nodeId = Guid.NewGuid();
        var inputId = Guid.NewGuid();
        var otherInputId = Guid.NewGuid();

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "wrong-kind-output",
                    expectedVersion = 1L,
                nodes = WithEntry(Node(
                        nodeId,
                        "script",
                        inputs:
                        [
                            Port(inputId, "source", AnySchema),
                            Port(otherInputId, "sink", AnySchema),
                        ],
                        outputs: []
                    )),
                connections = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = inputId,
                        inputPortId = otherInputId,
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain(inputId.ToString());
        body.ShouldContain("'source'");
        body.ShouldContain("exists as an input");
        body.ShouldContain($"node '{nodeId}'");
        body.ShouldContain("not an output");
    }

    [Fact]
    public async Task save_rejects_wrong_kind_port_as_input()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);
        var nodeId = Guid.NewGuid();
        var outputA = Guid.NewGuid();
        var outputB = Guid.NewGuid();

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "wrong-kind-input",
                    expectedVersion = 1L,
                nodes = WithEntry(Node(
                        nodeId,
                        "script",
                        inputs: [],
                        outputs:
                        [
                            Port(outputA, "a", AnySchema),
                            Port(outputB, "b", AnySchema),
                        ]
                    )),
                connections = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = outputA,
                        inputPortId = outputB,
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain(outputB.ToString());
        body.ShouldContain("'b'");
        body.ShouldContain("exists as an output");
        body.ShouldContain($"node '{nodeId}'");
        body.ShouldContain("not an input");
    }

    [Fact]
    public async Task save_rejects_fan_in_on_same_input()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);
        var outA = Guid.NewGuid();
        var outB = Guid.NewGuid();
        var inputId = Guid.NewGuid();

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "fan-in",
                    expectedVersion = 1L,
                nodes = WithEntry(Node(
                        Guid.NewGuid(),
                        "script",
                        inputs: [],
                        outputs: [Port(outA, "a", AnySchema)]
                    ),
                    Node(
                        Guid.NewGuid(),
                        "script",
                        inputs: [],
                        outputs: [Port(outB, "b", AnySchema)]
                    ),
                    Node(
                        Guid.NewGuid(),
                        "script",
                        inputs: [Port(inputId, "in", AnySchema)],
                        outputs: []
                    )),
                connections = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = outA,
                        inputPortId = inputId,
                    },
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = outB,
                        inputPortId = inputId,
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("already connected");
    }

    [Fact]
    public async Task save_rejects_cycles()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);
        var nodeA = Guid.NewGuid();
        var nodeB = Guid.NewGuid();
        var aOut = Guid.NewGuid();
        var aIn = Guid.NewGuid();
        var bOut = Guid.NewGuid();
        var bIn = Guid.NewGuid();

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "cycle",
                    expectedVersion = 1L,
                nodes = WithEntry(Node(
                        nodeA,
                        "script",
                        inputs: [Port(aIn, "in", AnySchema)],
                        outputs: [Port(aOut, "out", AnySchema)]
                    ),
                    Node(
                        nodeB,
                        "script",
                        inputs: [Port(bIn, "in", AnySchema)],
                        outputs: [Port(bOut, "out", AnySchema)]
                    )),
                connections = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = aOut,
                        inputPortId = bIn,
                    },
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = bOut,
                        inputPortId = aIn,
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("cycle");
        body.ShouldContain($"'{nodeA}'");
        body.ShouldContain($"'{nodeB}'");
        body.ShouldContain("involving nodes");
    }

    [Fact]
    public async Task save_allows_cycles_through_retry()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);
        var entry = WorkItemInputDefaults.CreateNode();
        var retryId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var gateId = Guid.NewGuid();
        var retryInput = Guid.NewGuid();
        var retryRetry = Guid.NewGuid();
        var retryOut = Guid.NewGuid();
        var planIn = Guid.NewGuid();
        var planOut = Guid.NewGuid();
        var gateIn = Guid.NewGuid();
        var gateApprove = Guid.NewGuid();
        var gateRework = Guid.NewGuid();

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "retry-loop",
                expectedVersion = 1L,
                nodes = new object[]
                {
                    EntryNode(entry.Id, entry.Outputs[0].Id),
                    Node(
                        retryId,
                        DefinitionStyle.Retry,
                        inputs:
                        [
                            Port(retryInput, "input", AnySchema),
                            Port(retryRetry, "retry", AnySchema),
                        ],
                        outputs: [Port(retryOut, "out", AnySchema)],
                        spec: new { maxRetries = 3 }
                    ),
                    Node(
                        planId,
                        "script",
                        inputs: [Port(planIn, "in", AnySchema)],
                        outputs: [Port(planOut, "out", AnySchema)]
                    ),
                    Node(
                        gateId,
                        DefinitionStyle.Gate,
                        inputs: [Port(gateIn, "in", AnySchema)],
                        outputs:
                        [
                            Port(gateApprove, "approved", AnySchema),
                            Port(gateRework, "rework", AnySchema),
                        ]
                    ),
                },
                connections = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = entry.Outputs[0].Id,
                        inputPortId = retryInput,
                    },
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = retryOut,
                        inputPortId = planIn,
                    },
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = planOut,
                        inputPortId = gateIn,
                    },
                    new
                    {
                        id = Guid.NewGuid(),
                        outputPortId = gateRework,
                        inputPortId = retryRetry,
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}/head");
        got.Nodes.ShouldContain(n => n.Id == retryId && n.Definition!.Style == DefinitionStyle.Retry);
        got.Nodes.ShouldContain(n => n.Id == gateId && n.Definition!.Style == DefinitionStyle.Gate);
        got.Nodes.Single(n => n.Id == gateId).Inputs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task save_can_remove_connections()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var producerId = Guid.NewGuid();
        var consumerId = Guid.NewGuid();
        var outputId = Guid.NewGuid();
        var inputId = Guid.NewGuid();
        var connectionId = Guid.NewGuid();
        var nodes = WithEntry(Node(
                producerId,
                "script",
                inputs: [],
                outputs: [Port(outputId, "out", AnySchema)]
            ),
            Node(
                consumerId,
                "script",
                inputs: [Port(inputId, "in", AnySchema)],
                outputs: []
            ));

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "linked",
                    nodes,
                    connections = new[]
                    {
                        new
                        {
                            id = connectionId,
                            outputPortId = outputId,
                            inputPortId = inputId,
                        },
                    },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "unlinked",
                    expectedVersion = 1L,
                    nodes,
                    connections = Array.Empty<object>(),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        got.Name.ShouldBe("unlinked");
        got.Version.ShouldBe(2);
        got.Connections.ShouldBeEmpty();
    }

    [Fact]
    public async Task save_rejects_missing_port_schema()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);
        var nodeId = Guid.NewGuid();
        var portId = Guid.NewGuid();

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "no-schema",
                    expectedVersion = 1L,
                nodes = WithEntry(new
                    {
                        id = nodeId,
                        name = "broken",
                        position = new { x = 0, y = 0 },
                        inputs = new[]
                        {
                            new
                            {
                                id = portId,
                                name = "in",
                                schema = (object?)null,
                            },
                        },
                        outputs = Array.Empty<object>(),
                        definition = new
                        {
                            style = "script",
                            spec = new { image = "orchestraion/node", body = "x" },
                        },
                    }),
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("missing a schema");
        body.ShouldContain("Node 'broken' port 'in'");
        body.ShouldNotContain(nodeId.ToString());
        body.ShouldNotContain(portId.ToString());
    }

    [Fact]
    public async Task save_twice_with_work_item_output_schema_id_does_not_collide()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var entryOut = Guid.NewGuid();
        var nodeIn = Guid.NewGuid();
        var scriptId = Guid.NewGuid();

        var nodes = new object[]
        {
            EntryNode(outputId: entryOut),
            Node(
                scriptId,
                "script",
                inputs: [Port(nodeIn, "in", new { type = "object" })],
                outputs: [],
                name: "first"
            ),
        };
        var connections = new[]
        {
            new
            {
                id = Guid.NewGuid(),
                outputPortId = entryOut,
                inputPortId = nodeIn,
            },
        };

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "with-id",
                    nodes,
                    connections,
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var first = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        first.ShouldNotBeNull();

        var secondSave = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "with-id-again",
                expectedVersion = first!.Version,
                nodes,
                connections,
            }
        );
        secondSave.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var body = await secondSave.Content.ReadAsStringAsync();
        body.ShouldNotContain("Overwriting registered schemas");
    }

    [Fact]
    public async Task save_workflow_replaces_name_and_nodes()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var firstNodeId = Guid.NewGuid();
        var secondNodeId = Guid.NewGuid();

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "draft",
                    nodes = WithEntry(Node(
                            firstNodeId,
                            "script",
                            inputs: [],
                            outputs: [],
                            spec: new { image = "orchestraion/node", body = "console.log(1)" }
                        )),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "saved",
                    expectedVersion = 1L,
                    nodes = WithEntry(Node(
                            secondNodeId,
                            "harness",
                            inputs: [Port(Guid.NewGuid(), "work", DocumentedStringSchema)],
                            outputs: [Port(Guid.NewGuid(), "done", DocumentedStringSchema)],
                            spec: new { identity = "worker" }
                        )),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        got.Name.ShouldBe("saved");
        got.Version.ShouldBe(2);
        got.Nodes.Count.ShouldBe(2);
        got.Nodes.ShouldContain(n => n.Definition!.Style == DefinitionStyle.WorkItemInput);
        got.Nodes.Single(n => n.Id == secondNodeId).Definition!.Style.ShouldBe("harness");
        got.Connections.ShouldBeEmpty();
    }

    [Fact]
    public async Task save_rejects_missing_definition_with_clear_reason()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();

        await CreateEmpty(client, workflowId);

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "draft",
                    expectedVersion = 1L,
                nodes = WithEntry(new
                    {
                        id = nodeId,
                        name = "unnamed-def",
                        position = new { x = 0, y = 0 },
                        inputs = Array.Empty<object>(),
                        outputs = Array.Empty<object>(),
                    }),
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain($"Node 'unnamed-def ({nodeId})' is missing a definition.");
    }

    [Fact]
    public async Task save_rejects_null_position_with_clear_reason()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();

        await CreateEmpty(client, workflowId);

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "draft",
                expectedVersion = 1L,
                nodes = WithEntry(new
                    {
                        id = nodeId,
                        name = "no-position",
                        position = (object?)null,
                        inputs = Array.Empty<object>(),
                        outputs = Array.Empty<object>(),
                        definition = new
                        {
                            style = "script",
                            spec = new { image = "orchestraion/node", body = "x" },
                        },
                    }),
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain($"Node 'no-position ({nodeId})' is missing a position.");
    }

    [Fact]
    public async Task save_rejects_unknown_definition_style_with_clear_reason()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();

        await CreateEmpty(client, workflowId);

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "draft",
                    expectedVersion = 1L,
                nodes = WithEntry(new
                    {
                        id = nodeId,
                        name = "bad-style",
                        position = new { x = 0, y = 0 },
                        inputs = Array.Empty<object>(),
                        outputs = Array.Empty<object>(),
                        definition = new { style = "container", spec = new { } },
                    }),
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("Unknown definition style 'container'");
        body.ShouldContain("harness");
        body.ShouldContain("script");
    }

    [Fact]
    public async Task save_rejects_unsupported_script_image_with_clear_reason()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();

        await CreateEmpty(client, workflowId);

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "draft",
                expectedVersion = 1L,
                nodes = WithEntry(new
                    {
                        id = nodeId,
                        name = "bad-image",
                        position = new { x = 0, y = 0 },
                        inputs = Array.Empty<object>(),
                        outputs = Array.Empty<object>(),
                        definition = new
                        {
                            style = "script",
                            spec = new { image = "orchestraion/python", body = "export const handler = () => ({})" },
                        },
                    }),
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("script image 'orchestraion/python' is not supported");
        body.ShouldContain("orchestraion/node");
    }

    [Fact]
    public async Task save_rejects_empty_script_body_with_clear_reason()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();

        await CreateEmpty(client, workflowId);

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "draft",
                expectedVersion = 1L,
                nodes = WithEntry(new
                    {
                        id = nodeId,
                        name = "empty-body",
                        position = new { x = 0, y = 0 },
                        inputs = Array.Empty<object>(),
                        outputs = Array.Empty<object>(),
                        definition = new
                        {
                            style = "script",
                            spec = new { image = "orchestraion/node", body = "" },
                        },
                    }),
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("requires a non-empty 'body'");
    }

    [Fact]
    public async Task save_rejects_skill_ref_without_capability_id()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();

        await CreateEmpty(client, workflowId);

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "draft",
                expectedVersion = 1L,
                nodes = WithEntry(new
                    {
                        id = nodeId,
                        name = "bad-skills",
                        position = new { x = 0, y = 0 },
                        inputs = Array.Empty<object>(),
                        outputs = Array.Empty<object>(),
                        definition = new
                        {
                            style = "harness",
                            spec = new
                            {
                                skills = new[] { new { skillVersionId = Guid.NewGuid() } },
                            },
                        },
                    }),
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("capabilityId");
    }

    [Fact]
    public async Task save_accepts_harness_skill_refs()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();
        var capabilityId = Guid.NewGuid();
        var versionId = Guid.NewGuid();

        await CreateEmpty(client, workflowId);

        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "draft",
                    expectedVersion = 1L,
                    nodes = WithEntry(new
                        {
                            id = nodeId,
                            name = "with-skills",
                            position = new { x = 0, y = 0 },
                            inputs = Array.Empty<object>(),
                            outputs = Array.Empty<object>(),
                            definition = new
                            {
                                style = "harness",
                                spec = new
                                {
                                    skills = new[]
                                    {
                                        new
                                        {
                                            capabilityId,
                                            skillVersionId = versionId,
                                        },
                                    },
                                },
                            },
                        }),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        var node = got.Nodes.Single(n => n.Id == nodeId);
        var skills = node.Definition!.Spec!.AsObject()["skills"]!.AsArray();
        skills.Count.ShouldBe(1);
        skills[0]!["capabilityId"]!.GetValue<string>().ShouldBe(capabilityId.ToString("D"));
        skills[0]!["skillVersionId"]!.GetValue<string>().ShouldBe(versionId.ToString("D"));
    }

    [Fact]
    public async Task save_drops_skills_from_script_nodes()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        var nodeId = Guid.NewGuid();

        await CreateEmpty(client, workflowId);

        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "draft",
                    expectedVersion = 1L,
                    nodes = WithEntry(new
                        {
                            id = nodeId,
                            name = "script-with-skills",
                            position = new { x = 0, y = 0 },
                            inputs = Array.Empty<object>(),
                            outputs = Array.Empty<object>(),
                            definition = new
                            {
                                style = "script",
                                spec = new
                                {
                                    image = "orchestraion/node",
                                    body = "x",
                                    skills = new[] { new { capabilityId = Guid.NewGuid() } },
                                },
                            },
                        }),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        var spec = got.Nodes.Single(n => n.Id == nodeId).Definition!.Spec!.AsObject();
        spec.ContainsKey("skills").ShouldBeFalse();
        spec["body"]!.GetValue<string>().ShouldBe("x");
    }

    [Fact]
    public async Task create_seeds_work_item_input_and_output_when_nodes_empty()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "empty",
                    nodes = Array.Empty<object>(),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        got.Name.ShouldBe("empty");
        got.Nodes.Select(n => n.Definition!.Style).ShouldBe([DefinitionStyle.WorkItemInput, DefinitionStyle.Output]);
        got.Nodes[0].Inputs.ShouldBeEmpty();
        got.Nodes[0].Outputs.Count.ShouldBe(1);
        got.Nodes[1].Inputs.Count.ShouldBe(1);
        got.Nodes[1].Outputs.ShouldBeEmpty();
        got.Connections.ShouldBeEmpty();
    }

    [Fact]
    public async Task save_rejects_graph_without_work_item_input()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "no-entry",
                expectedVersion = 1L,
                nodes = new[]
                {
                    Node(Guid.NewGuid(), "script", inputs: [], outputs: [], name: "alone"),
                },
            }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("work-item-input");
    }

    [Fact]
    public async Task create_attached_work_item_rejects_missing_workflow()
    {
        var client = _factory.CreateClient();
        _factory.WorkItemBus.Clear();
        var missingId = Guid.NewGuid();

        var response = await Post(
            client,
            "/create-attached-work-item",
            new
            {
                workItemId = Guid.NewGuid(),
                workflowId = missingId,
                data = new { hello = "world" },
                status = "pending",
                actor = "tester",
                reason = "attach",
            }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain(
            $"Workflow {missingId} does not exist."
        );
        _factory.WorkItemBus.Created.ShouldBeEmpty();
    }

    [Fact]
    public async Task create_attached_work_item_rejects_unstartable_workflow()
    {
        var client = _factory.CreateClient();
        _factory.WorkItemBus.Clear();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);
        await Publish(client, workflowId);

        var response = await Post(
            client,
            "/create-attached-work-item",
            new
            {
                workItemId = Guid.NewGuid(),
                workflowId,
                data = new { hello = "world" },
                status = "pending",
                actor = "tester",
                reason = "attach",
            }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("names nothing to run");
        _factory.WorkItemBus.Created.ShouldBeEmpty();
    }

    [Fact]
    public async Task create_attached_work_item_stamps_metadata_and_forwards_create()
    {
        var client = _factory.CreateClient();
        _factory.WorkItemBus.Clear();
        var workflowId = Guid.NewGuid();
        var workItemId = Guid.NewGuid();
        var entryOut = Guid.NewGuid();
        var nodeIn = Guid.NewGuid();

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "attachable",
                    nodes = new object[]
                    {
                        EntryNode(outputId: entryOut),
                        Node(
                            Guid.NewGuid(),
                            "script",
                            inputs: [Port(nodeIn, "in", new { type = "object" })],
                            outputs: []
                        ),
                    },
                    connections = new[]
                    {
                        new
                        {
                            id = Guid.NewGuid(),
                            outputPortId = entryOut,
                            inputPortId = nodeIn,
                        },
                    },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await Publish(client, workflowId);

        (
            await Post(
                client,
                "/create-attached-work-item",
                new
                {
                    workItemId,
                    workflowId,
                    data = new { feature = "x" },
                    status = "pending",
                    actor = "tester",
                    reason = "attach",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        _factory.WorkItemBus.Created.Count.ShouldBe(1);
        var created = _factory.WorkItemBus.Created[0];
        created.Id.ShouldBe(workItemId);
        created.Status.Value.ShouldBe("pending");
        created.Actor.ShouldBe("tester");
        created.Data["feature"]!.GetValue<string>().ShouldBe("x");
        created.Metadata.ShouldNotBeNull();
        WorkItemInputDefaults
            .TryReadAttachedWorkflowId(created.Metadata, out var attached)
            .ShouldBeTrue();
        attached.ShouldBe(workflowId);
        _factory.WorkItemBus.TrackedCreates.Count.ShouldBe(1);
    }

    [Fact]
    public async Task create_attached_work_item_retry_skips_ledger_and_retracks()
    {
        var client = _factory.CreateClient();
        _factory.WorkItemBus.Clear();
        var workflowId = Guid.NewGuid();
        var workItemId = Guid.NewGuid();
        var entryOut = Guid.NewGuid();
        var nodeIn = Guid.NewGuid();

        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "attach-retry",
                    nodes = new object[]
                    {
                        EntryNode(outputId: entryOut),
                        Node(
                            Guid.NewGuid(),
                            "script",
                            inputs: [Port(nodeIn, "in", new { type = "object" })],
                            outputs: []
                        ),
                    },
                    connections = new[]
                    {
                        new
                        {
                            id = Guid.NewGuid(),
                            outputPortId = entryOut,
                            inputPortId = nodeIn,
                        },
                    },
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await Publish(client, workflowId);

        _factory.WorkItemBus.SeedLedger(
            new CreateWorkItemApi.Command
            {
                Id = workItemId,
                Data = new JsonObject { ["feature"] = "x" },
                Status = "pending",
                Metadata = WorkItemInputDefaults.AttachmentMetadata(workflowId),
                Actor = "tester",
                Reason = "prior create",
            }
        );

        (
            await Post(
                client,
                "/create-attached-work-item",
                new
                {
                    workItemId,
                    workflowId,
                    data = new { feature = "x" },
                    status = "pending",
                    actor = "tester",
                    reason = "retry attach",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        _factory.WorkItemBus.Created.ShouldBeEmpty();
        _factory.WorkItemBus.TrackedCreates.Count.ShouldBe(1);
    }

    [Fact]
    public async Task start_attached_workflow_tracks_and_is_retry_safe()
    {
        var client = _factory.CreateClient();
        _factory.WorkItemBus.Clear();
        var workItemId = Guid.NewGuid();
        var workflowId = Guid.NewGuid();
        _factory.WorkItemBus.SeedLedger(
            new CreateWorkItemApi.Command
            {
                Id = workItemId,
                Data = new JsonObject(),
                Status = "pending",
                Metadata = WorkItemInputDefaults.AttachmentMetadata(workflowId),
                Actor = "tester",
                Reason = "seed",
            }
        );

        (
            await Post(
                client,
                "/start-attached-workflow",
                new
                {
                    workItemId,
                    actor = "tester",
                    reason = "start",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _factory.WorkItemBus.TrackedCreates.Count.ShouldBe(1);

        (
            await Post(
                client,
                "/start-attached-workflow",
                new
                {
                    workItemId,
                    actor = "tester",
                    reason = "retry start",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _factory.WorkItemBus.TrackedCreates.Count.ShouldBe(2);
    }

    [Fact]
    public async Task get_missing_workflow_returns_not_found()
    {
        var client = _factory.CreateClient();
        var missingId = Guid.NewGuid();

        var response = await QueryRaw(client, $"/get-workflow/{missingId}");
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain($"Workflow {missingId} not found.");
    }

    [Fact]
    public async Task delete_workflow_removes_it_from_list_and_get()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);

        (
            await Post(client, "/delete-workflow", new { id = workflowId })
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var list = await Query<ListWorkflowsApi.Response>(client, "/list-workflows");
        list.ShouldNotBeNull();
        list.Items.ShouldNotContain(x => x.Id == workflowId);

        var get = await QueryRaw(client, $"/get-workflow/{workflowId}");
        get.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task delete_missing_workflow_returns_not_found()
    {
        var client = _factory.CreateClient();
        var missingId = Guid.NewGuid();

        var response = await Post(client, "/delete-workflow", new { id = missingId });
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain($"Workflow {missingId} not found.");
    }

    [Fact]
    public async Task save_after_delete_returns_not_found()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);

        (
            await Post(client, "/delete-workflow", new { id = workflowId })
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var response = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "gone",
                expectedVersion = 1L,
                nodes = Array.Empty<object>(),
            }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain($"Workflow {workflowId} not found.");
    }

    [Fact]
    public async Task save_with_stale_version_returns_conflict_and_leaves_record()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);

        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "first",
                    expectedVersion = 1L,
                    nodes = WithEntry(Node(Guid.NewGuid(), "script", inputs: [], outputs: [], name: "a", x: 1, y: 2)),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var conflict = await Post(
            client,
            "/save-workflow",
            new
            {
                id = workflowId,
                name = "stale",
                expectedVersion = 1L,
                nodes = Array.Empty<object>(),
            }
        );
        conflict.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await conflict.Content.ReadAsStringAsync()).ShouldContain(
            "Workflow changed since it was opened."
        );

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        got.Name.ShouldBe("first");
        got.Version.ShouldBe(2);
        got.Nodes.Count.ShouldBe(2);
        var a = got.Nodes.Single(n => n.Name == "a");
        a.Position.X.ShouldBe(1);
        a.Position.Y.ShouldBe(2);
    }

    [Fact]
    public async Task save_overwrite_replaces_despite_stale_version()
    {
        var client = _factory.CreateClient();
        var workflowId = Guid.NewGuid();
        await CreateEmpty(client, workflowId);

        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "first",
                    expectedVersion = 1L,
                    nodes = WithEntry(Node(Guid.NewGuid(), "script", inputs: [], outputs: [], name: "old")),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(
                client,
                "/save-workflow",
                new
                {
                    id = workflowId,
                    name = "overwritten",
                    expectedVersion = 1L,
                    overwrite = true,
                    nodes = WithEntry(Node(
                            Guid.NewGuid(),
                            "harness",
                            inputs: [],
                            outputs: [],
                            name: "new",
                            x: 9,
                            y: 8
                        )),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var got = await Query<GetWorkflowApi.Response>(client, $"/get-workflow/{workflowId}");
        got.ShouldNotBeNull();
        got.Name.ShouldBe("overwritten");
        got.Version.ShouldBe(3);
        var created = got.Nodes.Single(n => n.Name == "new");
        created.Position.X.ShouldBe(9);
        created.Position.Y.ShouldBe(8);
        got.Nodes.ShouldContain(n => n.Definition!.Style == DefinitionStyle.WorkItemInput);
    }

    static async Task CreateEmpty(HttpClient client, Guid workflowId)
    {
        (
            await Post(
                client,
                "/create-workflow",
                new
                {
                    id = workflowId,
                    source = DefaultSource(workflowId),
                    name = "draft",
                    nodes = Array.Empty<object>(),
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    static object EntryNode(Guid? id = null, Guid? outputId = null, double x = 40, double y = 40) =>
        new
        {
            id = id ?? Guid.NewGuid(),
            name = WorkItemInputDefaults.DefaultNodeName,
            position = new { x, y },
            inputs = Array.Empty<object>(),
            outputs = new[]
            {
                new
                {
                    id = outputId ?? Guid.NewGuid(),
                    name = WorkItemInputDefaults.OutputPortName,
                    schema = WorkItemInputDefaults.OutputSchema,
                },
            },
            definition = new
            {
                style = DefinitionStyle.WorkItemInput,
                spec = new { inputSchema = "unknown" },
            },
        };

    static object[] WithEntry(params object[] nodes) => [EntryNode(), .. nodes];

    static object Node(
        Guid id,
        string style,
        object[] inputs,
        object[] outputs,
        object? spec = null,
        string? name = null,
        double x = 0,
        double y = 0
    ) =>
        new
        {
            id,
            name = name ?? $"node-{id.ToString()[..8]}",
            position = new { x, y },
            inputs,
            outputs,
            definition = new
            {
                style,
                spec = spec
                    ?? (
                        style == "harness"
                            ? (object)new { identity = "agent" }
                            : style == DefinitionStyle.WorkItemInput
                                ? (object)new { inputSchema = "unknown" }
                                : style == DefinitionStyle.Gate
                                    ? (object)
                                        new
                                        {
                                            body = "export async function handler() { return { ready: true }; }",
                                        }
                                    : style == DefinitionStyle.Retry
                                        ? (object)new { maxRetries = 3 }
                                        : new { image = "orchestraion/node", body = "return 1" }
                    ),
            },
        };

    static object Port(Guid id, string name, object schema) =>
        new
        {
            id,
            name,
            schema,
        };

    static async Task<HttpResponseMessage> Post(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        if (
            !response.IsSuccessStatusCode
            && response.StatusCode != HttpStatusCode.BadRequest
            && response.StatusCode != HttpStatusCode.NotFound
            && response.StatusCode != HttpStatusCode.Conflict
        )
        {
            var content = await response.Content.ReadAsStringAsync();
            throw new Exception($"{(int)response.StatusCode} {path}: {content}");
        }

        return response;
    }

    static async Task<T?> Query<T>(HttpClient client, string path)
    {
        var response = await QueryRaw(client, path);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions);
    }

    internal static async Task Publish(HttpClient client, Guid workflowId, string? versionRef = null)
    {
        var versions = await Query<ListWorkflowVersionsApi.Response>(
            client,
            $"/list-workflow-versions/{workflowId}"
        );
        var target = versionRef is null
            ? versions!.Items.Single(x => x.IsHead)
            : versions!.Items.Single(x => x.Version.ToString() == versionRef);
        (
            await Post(
                client,
                "/publish-workflow-version",
                new { id = workflowId, versionId = target.VersionId }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    static async Task<HttpResponseMessage> QueryRaw(HttpClient client, string path)
    {
        var request = new HttpRequestMessage(new HttpMethod("QUERY"), path)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        return await client.SendAsync(request);
    }
}
