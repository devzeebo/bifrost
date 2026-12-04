namespace Bifrost.Workflows.Content;

public sealed class WorkflowRepositoryOptions
{
    public const string SectionName = "Workflows:Repository";

    /// <summary>Git author recorded on commits Bifrost makes when a workflow is saved.</summary>
    public string AuthorName { get; set; } = "Bifrost";
    public string AuthorEmail { get; set; } = "bifrost@localhost";
}
