namespace Orchestraion.DelegateWorkflow.Content;

public sealed class DelegateWorkflowRepositoryOptions
{
    public const string SectionName = "DelegateWorkflows:Repository";

    /// <summary>Git author recorded on commits Orchestraion makes when a delegate workflow is saved.</summary>
    public string AuthorName { get; set; } = "Orchestraion";
    public string AuthorEmail { get; set; } = "orchestraion@localhost";
}
