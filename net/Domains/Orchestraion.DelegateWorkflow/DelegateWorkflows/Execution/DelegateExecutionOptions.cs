namespace Orchestraion.DelegateWorkflow.Execution;

public sealed class DelegateExecutionOptions
{
    public const string SectionName = "DelegateWorkflows:Execution";

    /// <summary>Ceiling on completed steps per run; guards runaway cycles.</summary>
    public int MaxSteps { get; set; } = 50;
}
