extern alias GitHub;
extern alias Secrets;

using Orchestraion.DelegateWorkflow.Contracts;
using Orchestraion.MessageBus;
using Orchestraion.Rpc;
using Orchestraion.Secrets.Contracts;
using Orchestraion.Workflows.Contracts;
using Secrets::Orchestraion.Secrets.Crypto;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Orchestraion.Rpc;
using Testcontainers.PostgreSql;

namespace Orchestraion.Tests.Api;

public sealed class GitHubApiFactory : WebApplicationFactory<GitHub::Program>, IAsyncLifetime
{
    readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16")
        .WithDatabase("orchestraion_github_test")
        .WithUsername("orchestraion")
        .WithPassword("orchestraion")
        .Build();

    string _connectionString = string.Empty;

    public FakeGitHubBus Bus { get; } = new();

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

            services.RemoveAll<IOrchestraionBus>();
            services.AddSingleton<IOrchestraionBus>(Bus);
        });
    }

    static bool IsRpcHostedService(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType?.Name is "RpcHostedService";
}

[CollectionDefinition("github-api")]
public sealed class GitHubApiCollection : ICollectionFixture<GitHubApiFactory>;

public sealed class FakeGitHubBus : IOrchestraionBus
{
    public string? WebhookSecret { get; set; } = "hook-secret";
    public List<object> Published { get; } = [];
    public List<object> Requested { get; } = [];

    public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
    {
        Published.Add(@event!);
        return Task.CompletedTask;
    }

    public Task<TResponse> Request<TRequest, TResponse>(
        TRequest request,
        CancellationToken cancellationToken = default
    )
    {
        Requested.Add(request!);
        if (request is RevealSecretApi.Query query)
        {
            if (WebhookSecret is null)
            {
                throw new BusException(
                    new BusError { Code = BusErrorCodes.NotFound, Message = "Secret not found." }
                );
            }

            object response = new RevealSecretApi.Response
            {
                Envelope = SecretEnvelopeCrypto.Seal(
                    query.PublicKey,
                    WebhookSecret,
                    $"reveal:{query.Name}:"
                ),
            };
            return Task.FromResult((TResponse)response);
        }

        if (request is CreateAttachedWorkItemApi.Command or CreateAttachedDelegateWorkItemApi.Command)
        {
            return Task.FromResult((TResponse)(object)Unit.Value);
        }

        throw new InvalidOperationException($"Unexpected bus request {typeof(TRequest).Name}.");
    }
}
