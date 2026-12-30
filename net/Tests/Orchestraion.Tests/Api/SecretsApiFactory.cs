extern alias Secrets;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Orchestraion.MessageBus;
using Orchestraion.Projects.Contracts;
using Orchestraion.Rpc;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace Orchestraion.Tests.Api;

public sealed class SecretsApiFactory : WebApplicationFactory<Secrets::Program>, IAsyncLifetime
{
    readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16")
        .WithDatabase("orchestraion_secrets_test")
        .WithUsername("orchestraion")
        .WithPassword("orchestraion")
        .Build();

    string _connectionString = string.Empty;

    public FakeProjectsBus Projects { get; } = new();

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
        builder.UseSetting(
            "Orchestraion:Secrets:MasterKey",
            "test-secrets-master-key-not-for-production"
        );

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRpcHost>();
            services.RemoveAll<RpcHost>();
            foreach (var descriptor in services.Where(IsRpcHostedService).ToList())
            {
                services.Remove(descriptor);
            }

            services.RemoveAll<IOrchestraionBus>();
            services.AddSingleton<IOrchestraionBus>(Projects);
        });
    }

    static bool IsRpcHostedService(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType?.Name is "RpcHostedService";
}

[CollectionDefinition("secrets-api")]
public sealed class SecretsApiCollection : ICollectionFixture<SecretsApiFactory>;

public sealed class FakeProjectsBus : IOrchestraionBus
{
    readonly Dictionary<Guid, GetProjectApi.Response> _projects = [];

    public void Seed(Guid id, string name = "project", bool archived = false) =>
        _projects[id] = new GetProjectApi.Response
        {
            Id = id,
            Name = name,
            IsArchived = archived,
            RepositoryIds = [],
        };

    public void Archive(Guid id)
    {
        if (_projects.TryGetValue(id, out var project))
        {
            _projects[id] = project with { IsArchived = true };
        }
    }

    public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<TResponse> Request<TRequest, TResponse>(
        TRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (request is GetProjectApi.Query query)
        {
            if (!_projects.TryGetValue(query.Id, out var project))
            {
                throw new BusException(
                    new BusError
                    {
                        Code = BusErrorCodes.NotFound,
                        Message = $"Project {query.Id} not found.",
                    }
                );
            }

            return Task.FromResult((TResponse)(object)project);
        }

        throw new InvalidOperationException($"Unexpected bus request {typeof(TRequest).Name}.");
    }
}

static class SecretsHttp
{
    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static async Task<HttpStatusCode> Post(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        return response.StatusCode;
    }

    public static async Task<HttpResponseMessage> Raw(
        HttpClient client,
        string path,
        object? body = null
    )
    {
        var request = new HttpRequestMessage(new HttpMethod("QUERY"), path)
        {
            Content = JsonContent.Create(body ?? new { }),
        };
        return await client.SendAsync(request);
    }

    public static async Task<T> Get<T>(HttpClient client, string path, object? body = null)
    {
        var response = await Raw(client, path, body);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return (await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions))!;
    }

    public static async Task<string> GetRawJson(HttpClient client, string path, object? body = null)
    {
        var response = await Raw(client, path, body);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }
}
