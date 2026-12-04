namespace Bifrost.Workflows.Contracts;

/// <summary>
/// Where a workflow definition lives: <c>repository | subpath | ref</c>. The ref is a branch or tag
/// whose commits are the versions of the workflow.
/// </summary>
public sealed record WorkflowSourceRef
{
    public required string Repository { get; init; }
    public string Subpath { get; init; } = "";
    public string Ref { get; init; } = "main";
}
