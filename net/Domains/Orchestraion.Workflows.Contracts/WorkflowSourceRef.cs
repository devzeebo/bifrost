using System.Text.Json.Serialization;

namespace Orchestraion.Workflows.Contracts;

/// <summary>
/// Where a workflow definition lives: <c>repository | subpath | ref</c>. The ref is a branch or tag
/// whose commits are the versions of the workflow.
/// </summary>
/// <remarks>
/// Instead of a free-form <see cref="Repository"/> URL, a source may name a repository registered in
/// the Projects domain via <see cref="RepositoryId"/>. The Workflows service resolves it when the
/// source is written: <see cref="Repository"/> becomes the registered URL (the id wins over any URL
/// supplied alongside it) and <see cref="Ref"/> defaults to the repository's default branch. The
/// resolved URL is stored as a snapshot, so later URL edits in Projects do not repoint existing
/// workflows; set the source again to pick them up.
/// </remarks>
public sealed record WorkflowSourceRef
{
    string? _ref;

    public string Repository { get; init; } = "";

    /// <summary>A repository registered in the Projects domain, or <c>null</c> for a free-form URL.</summary>
    public Guid? RepositoryId { get; init; }

    public string Subpath { get; init; } = "";

    /// <summary>Branch or tag; <c>main</c> unless set (or the referenced repository's default branch).</summary>
    public string Ref
    {
        get => _ref ?? "main";
        init => _ref = value;
    }

    /// <summary>Whether <see cref="Ref"/> was set explicitly rather than defaulted.</summary>
    [JsonIgnore]
    public bool IsRefSpecified => _ref is not null;
}
