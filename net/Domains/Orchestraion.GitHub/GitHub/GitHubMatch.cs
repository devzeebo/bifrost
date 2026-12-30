using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orchestraion.GitHub;

static class GitHubMatch
{
    public const string Source = "github";
    public const string WebhookSecretName = "github-webhook-secret";

    public static bool TryRead(JsonObject match, out string owner, out string repo, out int pullNumber)
    {
        owner = "";
        repo = "";
        pullNumber = 0;
        if (!TryString(match, "owner", out owner) || !TryString(match, "repo", out repo))
        {
            return false;
        }

        return TryPullNumber(match, out pullNumber);
    }

    public static bool Equals(string owner, string repo, int pullNumber, Documents.ArmedNodeWake arm) =>
        arm.PullNumber == pullNumber
        && string.Equals(arm.Owner, owner, StringComparison.OrdinalIgnoreCase)
        && string.Equals(arm.Repo, repo, StringComparison.OrdinalIgnoreCase);

    static bool TryString(JsonObject match, string name, out string value)
    {
        value = "";
        if (
            !match.TryGetPropertyValue(name, out var node)
            || node is null
            || node.GetValueKind() != JsonValueKind.String
            || node.GetValue<string>().Trim() is not { Length: > 0 } text
        )
        {
            return false;
        }

        value = text;
        return true;
    }

    static bool TryPullNumber(JsonObject match, out int pullNumber)
    {
        pullNumber = 0;
        if (!match.TryGetPropertyValue("pullNumber", out var node) || node is null)
        {
            return false;
        }

        if (node.GetValueKind() != JsonValueKind.Number)
        {
            return false;
        }

        try
        {
            pullNumber = node.GetValue<int>();
        }
        catch (InvalidOperationException)
        {
            pullNumber = Convert.ToInt32(node.GetValue<long>());
        }

        return pullNumber > 0;
    }
}
