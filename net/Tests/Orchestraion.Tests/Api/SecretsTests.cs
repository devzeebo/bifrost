extern alias Secrets;

using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Orchestraion.Secrets.Contracts;
using Secrets::Orchestraion.Secrets.Crypto;
using Secrets::Orchestraion.Secrets.Queries;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using static Orchestraion.Tests.Api.SecretsHttp;

namespace Orchestraion.Tests.Api;

[Collection("secrets-api")]
public class SecretsTests(SecretsApiFactory factory)
{
    [Fact]
    public async Task create_round_trips_metadata_without_the_value()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid();
        var name = $"github-token-{id:N}";
        const string value = "ghp_secret_value";

        (
            await Post(client, "/create-secret", await CreateBody(client, id, $" {name} ", value))
        ).ShouldBe(HttpStatusCode.NoContent);

        var secret = await Get<GetSecretApi.Response>(client, $"/get-secret/{id}");
        secret.Name.ShouldBe(name);
        secret.ProjectId.ShouldBeNull();

        var json = await GetRawJson(client, $"/get-secret/{id}");
        json.ShouldNotContain(value);
        json.ToLowerInvariant().ShouldNotContain("ciphertext");
        json.ToLowerInvariant().ShouldNotContain("salt");

        var listJson = await GetRawJson(client, "/list-secrets");
        listJson.ShouldNotContain(value);
        var list = await Get<ListSecretsApi.Response>(client, "/list-secrets");
        list.Items.ShouldContain(x => x.Id == id && x.Name == name);
    }

    [Fact]
    public async Task create_rejects_a_plaintext_value()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid();
        (
            await Post(
                client,
                "/create-secret",
                new { id, name = $"plain-{id:N}", value = "ghp_secret_value" }
            )
        ).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task public_key_query_returns_the_server_key()
    {
        var client = factory.CreateClient();
        var key = await Get<GetSecretsPublicKeyApi.Response>(client, "/get-secrets-public-key");

        key.Algorithm.ShouldBe(SecretEnvelopeCrypto.Algorithm);
        key.PublicKey.ShouldNotBeNullOrWhiteSpace();
        key.KeyId.ShouldBe(SecretEnvelopeCrypto.KeyId(key.PublicKey));
        var json = await GetRawJson(client, "/get-secrets-public-key");
        json.ShouldNotContain("PRIVATE");
    }

    [Fact]
    public async Task create_rejects_duplicate_name_in_the_same_scope()
    {
        var client = factory.CreateClient();
        var name = $"dup-global-{Guid.NewGuid():N}";
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        (
            await Post(client, "/create-secret", await CreateBody(client, first, name, "one"))
        ).ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(client, "/create-secret", await CreateBody(client, second, name, "two"))
        ).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task project_secret_requires_an_existing_unarchived_project()
    {
        var client = factory.CreateClient();
        var missing = Guid.NewGuid();
        var missingId = Guid.NewGuid();
        (
            await Post(
                client,
                "/create-secret",
                await CreateBody(client, missingId, "github-token", "x", missing)
            )
        ).ShouldBe(HttpStatusCode.BadRequest);

        var archived = Guid.NewGuid();
        factory.Projects.Seed(archived, archived: true);
        var archivedId = Guid.NewGuid();
        (
            await Post(
                client,
                "/create-secret",
                await CreateBody(client, archivedId, "github-token", "x", archived)
            )
        ).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task reveal_prefers_project_secret_then_falls_back_to_global()
    {
        var client = factory.CreateClient();
        var projectId = Guid.NewGuid();
        var name = $"github-token-{Guid.NewGuid():N}";
        factory.Projects.Seed(projectId);

        (
            await Post(
                client,
                "/create-secret",
                await CreateBody(client, Guid.NewGuid(), name, "global-token")
            )
        ).ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(
                client,
                "/create-secret",
                await CreateBody(client, Guid.NewGuid(), name, "project-token", projectId)
            )
        ).ShouldBe(HttpStatusCode.NoContent);

        await using var scope = factory.Services.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IQuerySession>();
        var protector = scope.ServiceProvider.GetRequiredService<ISecretProtector>();
        var transport = scope.ServiceProvider.GetRequiredService<ISecretsTransportKey>();

        using var caller = SecretEnvelopeCrypto.CreateKey();
        var publicKey = SecretEnvelopeCrypto.ExportPublicKey(caller);

        var overridden = await RevealSecretHandler.Handle(
            new RevealSecretApi.Query
            {
                Name = name,
                ProjectId = projectId,
                PublicKey = publicKey,
            },
            session,
            protector,
            transport
        );
        JsonSerializer.Serialize(overridden).ShouldNotContain("project-token");
        SecretEnvelopeCrypto
            .Open(
                caller,
                overridden.Envelope,
                SecretEnvelopeCrypto.RevealAssociatedData(name, projectId)
            )
            .ShouldBe("project-token");

        var global = await RevealSecretHandler.Handle(
            new RevealSecretApi.Query { Name = name, PublicKey = publicKey },
            session,
            protector,
            transport
        );
        JsonSerializer.Serialize(global).ShouldNotContain("global-token");
        SecretEnvelopeCrypto
            .Open(caller, global.Envelope, SecretEnvelopeCrypto.RevealAssociatedData(name, null))
            .ShouldBe("global-token");

        (
            await Raw(client, "/reveal-secret", new { name, publicKey })
        ).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task replace_and_delete_update_reads()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid();
        var name = $"rotate-me-{id:N}";
        (
            await Post(client, "/create-secret", await CreateBody(client, id, name, "old"))
        ).ShouldBe(HttpStatusCode.NoContent);
        (
            await Post(
                client,
                "/set-secret-value",
                new
                {
                    id,
                    envelope = await Seal(client, "new", SecretEnvelopeCrypto.SetAssociatedData(id)),
                }
            )
        ).ShouldBe(HttpStatusCode.NoContent);

        await using var scope = factory.Services.CreateAsyncScope();
        using var caller = SecretEnvelopeCrypto.CreateKey();
        var revealed = await RevealSecretHandler.Handle(
            new RevealSecretApi.Query
            {
                Name = name,
                PublicKey = SecretEnvelopeCrypto.ExportPublicKey(caller),
            },
            scope.ServiceProvider.GetRequiredService<IQuerySession>(),
            scope.ServiceProvider.GetRequiredService<ISecretProtector>(),
            scope.ServiceProvider.GetRequiredService<ISecretsTransportKey>()
        );
        SecretEnvelopeCrypto
            .Open(caller, revealed.Envelope, SecretEnvelopeCrypto.RevealAssociatedData(name, null))
            .ShouldBe("new");

        (await Post(client, "/delete-secret", new { id })).ShouldBe(HttpStatusCode.NoContent);
        (await Raw(client, $"/get-secret/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Get<ListSecretsApi.Response>(client, "/list-secrets"))
            .Items.ShouldNotContain(x => x.Id == id);
    }

    static async Task<object> CreateBody(
        HttpClient client,
        Guid id,
        string name,
        string value,
        Guid? projectId = null
    )
    {
        var envelope = await Seal(client, value, SecretEnvelopeCrypto.CreateAssociatedData(id));
        return projectId is { } scoped
            ? new { id, name, envelope, projectId = scoped }
            : new { id, name, envelope };
    }

    static async Task<SecretEnvelope> Seal(HttpClient client, string value, string associatedData)
    {
        var key = await Get<GetSecretsPublicKeyApi.Response>(client, "/get-secrets-public-key");
        return SecretEnvelopeCrypto.Seal(key.PublicKey, value, associatedData);
    }
}
