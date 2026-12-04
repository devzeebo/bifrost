using Bifrost.Workflows.Contracts;

namespace Bifrost.Workflows.Events;

public sealed record WorkflowSourceChanged
{
    public required WorkflowSourceRef Source { get; init; }
}
