namespace Orchestraion.Workflows.Git.LibGit2;

/// <summary>Settings for the libgit2 provider, bound from the <c>workflows.git.settings</c> section of config.yaml.</summary>
public sealed class LibGit2ProviderOptions
{
    /// <summary>Directory holding the bare clone cache. Defaults to a folder under the system temp path.</summary>
    public string? CacheDirectory { get; set; }

    /// <summary>HTTPS basic-auth user name (for token auth any non-empty value usually works).</summary>
    public string? Username { get; set; }

    /// <summary>HTTPS password or personal access token.</summary>
    public string? Token { get; set; }

    /// <summary>
    /// Creates a bare repository when a local-path repository does not exist yet. Intended for
    /// development and single-node setups where Orchestraion owns the repository.
    /// </summary>
    public bool InitializeMissingLocalRepositories { get; set; }

    /// <summary>Minimum interval between fetches of the same repository.</summary>
    public TimeSpan FetchInterval { get; set; } = TimeSpan.Zero;
}
