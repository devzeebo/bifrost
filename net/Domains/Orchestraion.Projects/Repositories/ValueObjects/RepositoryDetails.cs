namespace Orchestraion.Repositories.ValueObjects;

/// <summary>Normalized, validated name, URL, and default branch of a repository.</summary>
public sealed record RepositoryDetails(string Name, string Url, string DefaultBranch)
{
    public static RepositoryDetails From(string? name, string? url, string? defaultBranch)
    {
        var trimmedName = name?.Trim() ?? "";
        if (trimmedName.Length == 0)
        {
            throw new CommandValidationException("Name is required.");
        }

        var trimmedUrl = (url?.Trim() ?? "").TrimEnd('/');
        if (trimmedUrl.Length == 0)
        {
            throw new CommandValidationException("Url is required.");
        }

        var branch = defaultBranch?.Trim() ?? "";
        if (branch.Length == 0)
        {
            throw new CommandValidationException("DefaultBranch is required.");
        }

        return new RepositoryDetails(trimmedName, trimmedUrl, branch);
    }
}
