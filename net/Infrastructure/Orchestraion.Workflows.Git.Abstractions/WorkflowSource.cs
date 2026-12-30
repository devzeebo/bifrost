namespace Orchestraion.Workflows.Git;

/// <summary>
/// Locates a workflow definition inside a git repository: <c>repository | subpath | ref</c>.
/// </summary>
/// <param name="Repository">Repository location understood by the provider (URL or path).</param>
/// <param name="Subpath">Directory inside the repository holding the workflow. Empty means the repository root.</param>
/// <param name="Ref">Branch or tag name that versions of the workflow are tracked on.</param>
public sealed record WorkflowSource(string Repository, string Subpath, string Ref)
{
    public static string NormalizeSubpath(string? subpath) =>
        (subpath ?? string.Empty).Replace('\\', '/').Trim('/');

    public WorkflowSource Normalize() =>
        new(Repository.Trim(), NormalizeSubpath(Subpath), Ref.Trim());
}
