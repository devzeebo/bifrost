namespace Bifrost.DelegateWorkflow.Events;

public sealed record DelegateWorkflowSourceChanged
{
    public required DelegateWorkflowSourceRef Source { get; init; }
}
