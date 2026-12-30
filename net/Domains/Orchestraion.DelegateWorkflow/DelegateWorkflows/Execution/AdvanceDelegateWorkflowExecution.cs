namespace Orchestraion.DelegateWorkflow.Execution;

public sealed record AdvanceDelegateWorkflowExecution
{
    public required Guid RootWorkItemId { get; init; }
}
