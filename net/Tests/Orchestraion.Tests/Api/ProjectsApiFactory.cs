extern alias Projects;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Orchestraion.Rpc;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace Orchestraion.Tests.Api;

public sealed class ProjectsApiFactory : WebApplicationFactory<Projects::Program>, IAsyncLifetime
{
    readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16")
        .WithDatabase("orchestraion_projects_test")
        .WithUsername("orchestraion")
        .WithPassword("orchestraion")
        .Build();

    string _connectionString = string.Empty;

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

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRpcHost>();
            services.RemoveAll<RpcHost>();
            foreach (var descriptor in services.Where(IsRpcHostedService).ToList())
            {
                services.Remove(descriptor);
            }
        });
    }

    static bool IsRpcHostedService(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType?.Name is "RpcHostedService";
}

[CollectionDefinition("projects-api")]
public sealed class ProjectsApiCollection : ICollectionFixture<ProjectsApiFactory>;

/// <summary>HTTP helpers shared by the Projects API tests.</summary>
static class ProjectsHttp
{
    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static async Task<HttpStatusCode> Post(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        return response.StatusCode;
    }

    /// <summary>Queries use the HTTP QUERY method with a JSON body.</summary>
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
}
