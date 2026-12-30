extern alias Skills;

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Orchestraion.Ai;
using Orchestraion.Rpc;
using Orchestraion.Skills.Contracts;
using Marten;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Testcontainers.PostgreSql;

namespace Orchestraion.Tests.Api;

public sealed class FakeModelClient : IModelClient
{
    public Func<ModelRequest, CancellationToken, Task<ModelResponse>>? Handler { get; set; }

    public int CallCount { get; private set; }

    public Task<ModelResponse> CreateResponse(
        ModelRequest request,
        CancellationToken ct = default
    )
    {
        CallCount++;
        if (Handler is not null)
        {
            return Handler(request, ct);
        }

        return Task.FromResult(
            Completed(
                "fake eval answer",
                new LineUsage
                {
                    InputTokens = 11,
                    OutputTokens = 7,
                    TotalTokens = 18,
                    Cost = 0.02,
                }
            )
        );
    }

    public static ModelResponse Completed(string text, LineUsage? usage = null) =>
        new()
        {
            Status = "completed",
            Output =
            [
                JsonSerializer.SerializeToElement(
                    new
                    {
                        type = "message",
                        role = "assistant",
                        content = new[] { new { type = "output_text", text } },
                    }
                ),
            ],
            Usage = usage,
        };
}

public sealed class SkillsApiFactory : WebApplicationFactory<Skills::Program>, IAsyncLifetime
{
    readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16")
        .WithDatabase("orchestraion_skills_test")
        .WithUsername("orchestraion")
        .WithPassword("orchestraion")
        .Build();

    string _connectionString = string.Empty;

    public FakeModelClient ModelClient { get; } = new();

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
        builder.UseSetting("Ai:ApiKey", "test-key");
        builder.UseSetting("Ai:BaseUrl", "https://example.test/v1/");
        builder.UseSetting("Ai:Model", "test-model");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRpcHost>();
            services.RemoveAll<RpcHost>();
            foreach (var descriptor in services.Where(IsRpcHostedService).ToList())
            {
                services.Remove(descriptor);
            }

            services.RemoveAll<IModelClient>();
            services.AddSingleton<IModelClient>(ModelClient);
        });
    }

    static bool IsRpcHostedService(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType?.Name is "RpcHostedService";
}

[CollectionDefinition("skills")]
public sealed class SkillsCollection : ICollectionFixture<SkillsApiFactory>;

[Collection("skills")]
public class SkillsCapabilityTests
{
    readonly SkillsApiFactory _factory;
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public SkillsCapabilityTests(SkillsApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task create_get_and_list_capability()
    {
        var client = _factory.CreateClient();
        var id = Guid.NewGuid();
        var name = $"Capability {id:N}"[..24];
        var ask = "Describe what the work should do in plain language.";

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id,
                    name,
                    ask,
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var detail = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        detail.ShouldNotBeNull();
        detail.Id.ShouldBe(id);
        detail.Name.ShouldBe(name);
        detail.Ask.ShouldBe(ask);
        detail.Criteria.ShouldBeEmpty();
        detail.Evals.ShouldBeEmpty();
        detail.HasPublishedSkill.ShouldBeFalse();

        var list = await Query<ListCapabilitiesApi.Response>(client, "/list-capabilities");
        list.ShouldNotBeNull();
        list.Items.ShouldContain(x =>
            x.Id == id && x.Name == name && x.HasPublishedSkill == false
        );
    }

    [Fact]
    public async Task amend_ask_and_rename_capability()
    {
        var client = _factory.CreateClient();
        var id = Guid.NewGuid();

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id,
                    name = "Original name",
                    ask = "Original ask",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(
                client,
                "/amend-capability-ask",
                new { id, ask = "  Amended ask for the capability.  " }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.OK);

        (
            await Post(client, "/rename-capability", new { id, name = "  Renamed capability  " })
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var detail = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        detail.ShouldNotBeNull();
        detail.Ask.ShouldBe("Amended ask for the capability.");
        detail.Name.ShouldBe("Renamed capability");

        var list = await Query<ListCapabilitiesApi.Response>(client, "/list-capabilities");
        list.ShouldNotBeNull();
        list.Items.ShouldContain(x => x.Id == id && x.Name == "Renamed capability");
    }

    [Fact]
    public async Task create_rejects_blank_name_or_ask()
    {
        var client = _factory.CreateClient();

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id = Guid.NewGuid(),
                    name = "   ",
                    ask = "A real ask",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id = Guid.NewGuid(),
                    name = "Named",
                    ask = "",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task create_rejects_duplicate_id()
    {
        var client = _factory.CreateClient();
        var id = Guid.NewGuid();

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id,
                    name = "First",
                    ask = "Ask",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id,
                    name = "Second",
                    ask = "Other ask",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task get_unknown_capability_is_bad_request()
    {
        var client = _factory.CreateClient();
        var response = await SendQuery(client, $"/get-capability/{Guid.NewGuid()}");
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task create_rejects_duplicate_name()
    {
        var client = _factory.CreateClient();
        var holderId = Guid.NewGuid();
        var name = $"Dup {holderId:N}"[..24];

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id = holderId,
                    name,
                    ask = "First ask",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var response = await Post(
            client,
            "/create-capability",
            new
            {
                id = Guid.NewGuid(),
                name,
                ask = "Second ask",
            }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain(holderId.ToString());
    }

    [Fact]
    public async Task create_rejects_duplicate_name_after_trim()
    {
        var client = _factory.CreateClient();
        var holderId = Guid.NewGuid();
        var name = $"Trim {holderId:N}"[..24];

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id = holderId,
                    name,
                    ask = "First ask",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var response = await Post(
            client,
            "/create-capability",
            new
            {
                id = Guid.NewGuid(),
                name = $" {name} ",
                ask = "Second ask",
            }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain(holderId.ToString());
    }

    [Fact]
    public async Task rename_rejects_name_held_by_another()
    {
        var client = _factory.CreateClient();
        var holderId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var heldName = $"Held {holderId:N}"[..24];
        var otherName = $"Other {otherId:N}"[..24];

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id = holderId,
                    name = heldName,
                    ask = "Holder ask",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id = otherId,
                    name = otherName,
                    ask = "Other ask",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var response = await Post(
            client,
            "/rename-capability",
            new { id = otherId, name = $" {heldName} " }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain(holderId.ToString());

        var detail = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{otherId}");
        detail.ShouldNotBeNull();
        detail.Name.ShouldBe(otherName);
    }

    [Fact]
    public async Task rename_to_current_name_is_noop()
    {
        var client = _factory.CreateClient();
        var id = Guid.NewGuid();
        var name = $"Noop {id:N}"[..24];

        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id,
                    name,
                    ask = "Ask",
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using (
            var session = _factory.Services.GetRequiredService<IDocumentStore>().QuerySession()
        )
        {
            (await session.Events.FetchStreamAsync(id)).Count.ShouldBe(2);
        }

        (
            await Post(client, "/rename-capability", new { id, name = $"  {name}  " })
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var detail = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        detail.ShouldNotBeNull();
        detail.Name.ShouldBe(name);
        detail.Ask.ShouldBe("Ask");

        await using (
            var session = _factory.Services.GetRequiredService<IDocumentStore>().QuerySession()
        )
        {
            (await session.Events.FetchStreamAsync(id)).Count.ShouldBe(2);
        }
    }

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

    static Task<T?> Query<T>(HttpClient client, string path) => Query<T>(client, path, new { });

    static async Task<T?> Query<T>(HttpClient client, string path, object body)
    {
        var response = await SendQuery(client, path, body);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions);
    }

    static Task<HttpResponseMessage> SendQuery(HttpClient client, string path) =>
        SendQuery(client, path, new { });

    static async Task<HttpResponseMessage> SendQuery(HttpClient client, string path, object body)
    {
        var request = new HttpRequestMessage(new HttpMethod("QUERY"), path)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json"
            ),
        };
        return await client.SendAsync(request);
    }
}
