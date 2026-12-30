namespace Orchestraion.Workflows.Git;

/// <summary>A file relative to a workflow subpath. Paths always use forward slashes.</summary>
public sealed record GitFile(string Path, byte[] Content)
{
    public static GitFile Text(string path, string content) =>
        new(path, new System.Text.UTF8Encoding(false).GetBytes(content));

    public string ReadText() => new System.Text.UTF8Encoding(false).GetString(Content);
}
