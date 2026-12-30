extern alias Workflows;

using Microsoft.Extensions.Options;
using Workflows::Orchestraion.Workflows.Content;

namespace Orchestraion.Tests.Support;

/// <summary>A resolver with no git provider, for hosts that only exercise the bus fallback.</summary>
public static class TestWorkflowResolver
{
    public static WorkflowResolver Instance { get; } =
        new(new WorkflowContentStore(null!, Options.Create(new WorkflowRepositoryOptions())));
}
