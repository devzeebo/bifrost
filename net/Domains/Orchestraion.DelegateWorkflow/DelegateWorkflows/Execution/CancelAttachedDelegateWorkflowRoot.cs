namespace Orchestraion.DelegateWorkflow.Execution;

/// <summary>
/// Cancels a delegate root and its in-flight sub-workflow run. Shares the sequential local queue with
/// <see cref="AdvanceDelegateWorkflowExecution"/> so scheduling cannot interleave with cancel.
/// </summary>
public sealed record CancelAttachedDelegateWorkflowRoot
{
    public required Guid RootWorkItemId { get; init; }
    public required string Actor { get; init; }
    public required string Reason { get; init; }
}
