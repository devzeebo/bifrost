using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Orchestraion.GitHub.Contracts;
using Orchestraion.GitHub.Documents;
using Orchestraion.GitHub.Secrets;
using Orchestraion.GitHub.WebhookRules;
using Orchestraion.MessageBus;
using Orchestraion.Wake.Contracts;
using Marten;

namespace Orchestraion.GitHub.Hooks;

static class GitHubWebhook
{
    public static async Task<IResult> Handle(
        HttpRequest request,
        GitHubWebhookSecret secrets,
        IQuerySession session,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, cancellationToken);
        var body = buffer.ToArray();

        var secret = await secrets.Reveal(cancellationToken);
        if (string.IsNullOrWhiteSpace(secret) || !SignatureMatches(body, request.Headers["X-Hub-Signature-256"], secret))
        {
            return Results.Unauthorized();
        }

        var eventName = request.Headers["X-GitHub-Event"].ToString();
        if (string.Equals(eventName, "ping", StringComparison.OrdinalIgnoreCase))
        {
            return Results.Ok();
        }

        if (!TryParsePayload(body, out var payload))
        {
            return Results.Ok();
        }

        var deliveryId = request.Headers["X-GitHub-Delivery"].ToString();
        TryReadRepository(payload, out var owner, out var repo);
        var action = ReadAction(payload);

        if (
            string.Equals(eventName, "pull_request", StringComparison.OrdinalIgnoreCase)
            || string.Equals(eventName, "pull_request_review", StringComparison.OrdinalIgnoreCase)
        )
        {
            if (TryReadPullNumber(payload, out var pullNumber) && owner.Length > 0 && repo.Length > 0)
            {
                await bus.Publish(
                    new GitHubWebhookReceived
                    {
                        Event = eventName,
                        DeliveryId = deliveryId,
                        Owner = owner,
                        Repo = repo,
                        PullNumber = pullNumber,
                        Payload = payload,
                    },
                    cancellationToken
                );

                var arms = await session
                    .Query<ArmedNodeWake>()
                    .Where(arm => arm.PullNumber == pullNumber)
                    .ToListAsync(cancellationToken);
                foreach (var arm in arms.Where(arm => GitHubMatch.Equals(owner, repo, pullNumber, arm)))
                {
                    await bus.Publish(
                        new WakeNode { WorkItemId = arm.WorkItemId, NodeId = arm.NodeId },
                        cancellationToken
                    );
                }
            }
        }

        var rules = await session.Query<WebhookRule>().ToListAsync(cancellationToken);
        foreach (var rule in rules.Where(rule => WebhookRuleMatch.Matches(rule, eventName, owner, repo, action)))
        {
            await WebhookRuleMatch.Start(rule, eventName, deliveryId, payload, bus, cancellationToken);
        }

        return Results.Ok();
    }

    static bool SignatureMatches(byte[] body, string? header, string secret)
    {
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var provided = header["sha256=".Length..].Trim();
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
        var expected = Convert.ToHexString(hash).ToLowerInvariant();
        var actual = provided.ToLowerInvariant();
        if (actual.Length != expected.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(actual),
            Encoding.ASCII.GetBytes(expected)
        );
    }

    static bool TryParsePayload(byte[] body, out JsonObject payload)
    {
        payload = [];
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(body);
        }
        catch (Exception)
        {
            return false;
        }

        if (parsed is not JsonObject obj)
        {
            return false;
        }

        payload = obj;
        return true;
    }

    static string ReadAction(JsonObject payload)
    {
        if (
            payload["action"] is JsonValue actionValue
            && actionValue.TryGetValue<string>(out var action)
            && !string.IsNullOrWhiteSpace(action)
        )
        {
            return action.Trim();
        }

        return "";
    }

    static void TryReadRepository(JsonObject payload, out string owner, out string repo)
    {
        var repository = payload["repository"] as JsonObject;
        owner = repository?["owner"]?["login"]?.GetValue<string>()?.Trim() ?? "";
        repo = repository?["name"]?.GetValue<string>()?.Trim() ?? "";
    }

    static bool TryReadPullNumber(JsonObject payload, out int pullNumber)
    {
        pullNumber = 0;
        var numberNode = payload["pull_request"]?["number"] ?? payload["number"];
        if (numberNode is null || numberNode.GetValueKind() != System.Text.Json.JsonValueKind.Number)
        {
            return false;
        }

        try
        {
            pullNumber = numberNode.GetValue<int>();
        }
        catch (InvalidOperationException)
        {
            pullNumber = Convert.ToInt32(numberNode.GetValue<long>());
        }

        return pullNumber > 0;
    }
}
