using Orchestraion.Workflows.Contracts;

namespace Orchestraion.Workflows.Events;

public sealed record WorkflowSourceChanged
{
    public required WorkflowSourceRef Source { get; init; }
}
