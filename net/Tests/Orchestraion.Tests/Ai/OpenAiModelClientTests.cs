using System.Net.Http;
using System.Text.Json;
using Orchestraion.Ai;
using Flurl.Http;
using Flurl.Http.Configuration;
using Flurl.Http.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Orchestraion.Tests.Ai;

public class OpenAiModelClientTests
{
    [Fact]
    public async Task CreateResponse_maps_provider_payload_and_usage()
    {
        using var httpTest = new HttpTest();
        httpTest.RespondWith(
            """
            {
              "status": "completed",
              "output": [
                {
                  "type": "message",
                  "role": "assistant",
                  "content": [{"type": "output_text", "text": "hello"}]
                }
              ],
              "usage": {
                "input_tokens": 3,
                "output_tokens": 4,
                "total_tokens": 7
              }
            }
            """
        );

        var client = CreateClient();
        var response = await client.CreateResponse(
            new ModelRequest
            {
                Model = "m1",
                Input = [JsonDocument.Parse("\"hi\"").RootElement.Clone()],
                Tools = [],
                SessionId = "session-1",
                Instructions = "be brief",
            }
        );

        response.Status.ShouldBe("completed");
        response.OutputText.ShouldBe("hello");
        response.Output.Count.ShouldBe(1);
        response.Usage.ShouldNotBeNull();
        response.Usage!.InputTokens.ShouldBe(3);
        response.Usage.OutputTokens.ShouldBe(4);
        response.Usage.TotalTokens.ShouldBe(7);

        httpTest
            .ShouldHaveCalled("https://example.test/v1/responses")
            .WithVerb(HttpMethod.Post)
            .WithOAuthBearerToken("sk-test")
            .WithRequestBody("*\"model\"*")
            .WithRequestBody("*\"m1\"*")
            .WithRequestBody("*\"store\":false*")
            .WithRequestBody("*\"stream\":false*")
            .WithRequestBody("*\"instructions\"*");
    }

    [Fact]
    public async Task OutputText_joins_message_output_text_parts_and_ignores_other_items()
    {
        using var httpTest = new HttpTest();
        httpTest.RespondWith(
            """
            {
              "status": "completed",
              "output": [
                {"type": "reasoning", "content": [{"type": "reasoning_text", "text": "thinking"}]},
                {
                  "type": "message",
                  "role": "assistant",
                  "content": [
                    {"type": "output_text", "text": "{\"workflow\":"},
                    {"type": "refusal", "refusal": "ignored"},
                    {"type": "output_text", "text": "\"a\"}"}
                  ]
                }
              ]
            }
            """
        );

        var response = await CreateClient().CreateResponse(
            new ModelRequest
            {
                Input = [JsonDocument.Parse("\"hi\"").RootElement.Clone()],
                Tools = [],
                SessionId = "session-1",
            }
        );

        response.OutputText.ShouldBe("""{"workflow":"a"}""");
    }

    [Fact]
    public async Task CreateResponse_sends_text_format_for_structured_output()
    {
        using var httpTest = new HttpTest();
        httpTest.RespondWith(
            """{"status":"completed","output":[{"type":"message","content":[{"type":"output_text","text":"{}"}]}]}"""
        );

        var client = CreateClient();
        await client.CreateResponse(
            new ModelRequest
            {
                Input = [],
                Tools = [],
                SessionId = "session-1",
                TextFormat = new TextFormat
                {
                    Name = "route",
                    Strict = true,
                    Schema = JsonDocument.Parse("""{"type":"object"}""").RootElement.Clone(),
                },
            }
        );

        httpTest
            .ShouldHaveCalled("https://example.test/v1/responses")
            .WithRequestBody(
                "*\"text\":{\"format\":{\"type\":\"json_schema\",\"name\":\"route\",\"strict\":true,\"schema\":{\"type\":\"object\"}}}*"
            );
    }

    [Fact]
    public async Task CreateResponse_omits_text_format_by_default()
    {
        using var httpTest = new HttpTest();
        httpTest.RespondWith(
            """{"status":"completed","output":[{"type":"message","content":[{"type":"output_text","text":"ok"}]}]}"""
        );

        var client = CreateClient();
        await client.CreateResponse(
            new ModelRequest
            {
                Input = [],
                Tools = [],
                SessionId = "session-1",
            }
        );

        httpTest.CallLog.Single().RequestBody.ShouldNotContain("\"text\"");
    }

    [Fact]
    public async Task CreateResponse_falls_back_to_configured_model()
    {
        using var httpTest = new HttpTest();
        httpTest.RespondWith(
            """{"status":"completed","output":[{"type":"message","content":[{"type":"output_text","text":"ok"}]}]}"""
        );

        var client = CreateClient(model: "configured-model");
        await client.CreateResponse(
            new ModelRequest
            {
                Input = [],
                Tools = [],
                SessionId = "session-1",
            }
        );

        httpTest
            .ShouldHaveCalled("https://example.test/v1/responses")
            .WithRequestBody("*\"configured-model\"*");
    }

    [Fact]
    public async Task CreateResponse_throws_when_model_is_not_configured()
    {
        using var httpTest = new HttpTest();
        var client = CreateClient(model: " ");

        var ex = await Should.ThrowAsync<ModelClientException>(() =>
            client.CreateResponse(
                new ModelRequest
                {
                    Input = [],
                    Tools = [],
                    SessionId = "session-1",
                }
            )
        );

        ex.Message.ShouldContain("AI model is not configured");
        httpTest.ShouldNotHaveMadeACall();
    }

    [Fact]
    public async Task CreateResponse_throws_when_provider_returns_non_success()
    {
        using var httpTest = new HttpTest();
        httpTest.RespondWith("upstream down", 502);

        var client = CreateClient();
        var ex = await Should.ThrowAsync<ModelClientException>(() =>
            client.CreateResponse(
                new ModelRequest
                {
                    Model = "m1",
                    Input = [],
                    Tools = [],
                    SessionId = "session-1",
                }
            )
        );

        ex.StatusCode.ShouldBe(502);
        ex.Message.ShouldContain("502");
        ex.Message.ShouldContain("upstream down");
    }

    [Fact]
    public async Task CreateResponse_throws_when_provider_returns_invalid_json()
    {
        using var httpTest = new HttpTest();
        httpTest.RespondWith("not-json");

        var client = CreateClient();
        var ex = await Should.ThrowAsync<ModelClientException>(() =>
            client.CreateResponse(
                new ModelRequest
                {
                    Model = "m1",
                    Input = [],
                    Tools = [],
                    SessionId = "session-1",
                }
            )
        );

        ex.Message.ShouldContain("invalid response");
        ex.InnerException.ShouldBeAssignableTo<JsonException>();
    }

    [Fact]
    public async Task CreateResponse_throws_when_provider_returns_empty_body()
    {
        using var httpTest = new HttpTest();
        httpTest.RespondWith("");

        var client = CreateClient();
        var ex = await Should.ThrowAsync<ModelClientException>(() =>
            client.CreateResponse(
                new ModelRequest
                {
                    Model = "m1",
                    Input = [],
                    Tools = [],
                    SessionId = "session-1",
                }
            )
        );

        ex.Message.ShouldContain("empty response");
    }

    [Fact]
    public async Task CreateResponse_throws_when_provider_is_unreachable()
    {
        using var httpTest = new HttpTest();
        httpTest.SimulateException(new HttpRequestException("connection refused"));

        var client = CreateClient();
        var ex = await Should.ThrowAsync<ModelClientException>(() =>
            client.CreateResponse(
                new ModelRequest
                {
                    Model = "m1",
                    Input = [],
                    Tools = [],
                    SessionId = "session-1",
                }
            )
        );

        ex.Message.ShouldContain("could not be reached");
        ex.InnerException.ShouldNotBeNull();
    }

    [Fact]
    public async Task CreateResponse_throws_timeout_when_request_is_canceled_by_http_client()
    {
        using var httpTest = new HttpTest();
        httpTest.SimulateTimeout();

        var client = CreateClient();
        var ex = await Should.ThrowAsync<ModelClientException>(() =>
            client.CreateResponse(
                new ModelRequest
                {
                    Model = "m1",
                    Input = [],
                    Tools = [],
                    SessionId = "session-1",
                }
            )
        );

        ex.Message.ShouldContain("timed out");
        ex.InnerException.ShouldBeOfType<FlurlHttpTimeoutException>();
    }

    [Fact]
    public void AddOrchestraionAi_registers_configured_model_client()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Ai:ApiKey"] = "sk-test",
                    ["Ai:BaseUrl"] = "https://example.test/v1/",
                    ["Ai:Model"] = "configured-model",
                }
            )
            .Build();

        var services = new ServiceCollection();
        services.AddOrchestraionAi(configuration);
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IModelClient>().ShouldBeOfType<OpenAiModelClient>();
        provider.GetRequiredService<IFlurlClientCache>().ShouldNotBeNull();
        provider.GetRequiredService<IOptions<AiClientOptions>>().Value.Model.ShouldBe(
            "configured-model"
        );
    }

    [Fact]
    public void AddOrchestraionAi_throws_when_Ai_section_is_incomplete()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();

        Should.Throw<InvalidOperationException>(() => services.AddOrchestraionAi(configuration));
    }

    static OpenAiModelClient CreateClient(string model = "m1")
    {
        var clients = new FlurlClientCache().Add(
            AiClientOptions.HttpClientName,
            "https://example.test/v1/",
            builder => builder.WithAutoRedirect(false)
        );
        var options = new TestOptionsMonitor<AiClientOptions>(
            new AiClientOptions
            {
                ApiKey = "sk-test",
                BaseUrl = "https://example.test/v1/",
                Model = model,
            }
        );
        return new OpenAiModelClient(clients, options);
    }

    sealed class TestOptionsMonitor<T>(T currentValue) : IOptionsMonitor<T>
    {
        public T CurrentValue => currentValue;

        public T Get(string? name) => currentValue;

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
