using System.Text.Json.Serialization;

namespace Orchestraion.DelegateWorkflow.Contracts;

/// <summary>
/// Where a delegate workflow definition lives: <c>repository | subpath | ref</c>. The ref is a branch
/// or tag whose commits are the versions of the delegate workflow.
/// </summary>
/// <remarks>
/// A source may name a repository registered in the Projects domain via <see cref="RepositoryId"/>;
/// it is resolved to the registered URL (and default branch when no ref is given) when written.
/// </remarks>
public sealed record DelegateWorkflowSourceRef
{
    string? _ref;

    public string Repository { get; init; } = "";

    public Guid? RepositoryId { get; init; }

    public string Subpath { get; init; } = "";

    public string Ref
    {
        get => _ref ?? "main";
        init => _ref = value;
    }

    [JsonIgnore]
    public bool IsRefSpecified => _ref is not null;
}
