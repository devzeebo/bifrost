namespace Bifrost.DelegateWorkflow.Content;

public sealed class DelegateWorkflowRepositoryOptions
{
    public const string SectionName = "DelegateWorkflows:Repository";

    /// <summary>Git author recorded on commits Bifrost makes when a delegate workflow is saved.</summary>
    public string AuthorName { get; set; } = "Bifrost";
    public string AuthorEmail { get; set; } = "bifrost@localhost";
}
