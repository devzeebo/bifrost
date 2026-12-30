namespace Orchestraion.Workflows.Content;

public sealed class WorkflowRepositoryOptions
{
    public const string SectionName = "Workflows:Repository";

    /// <summary>Git author recorded on commits Orchestraion makes when a workflow is saved.</summary>
    public string AuthorName { get; set; } = "Orchestraion";
    public string AuthorEmail { get; set; } = "orchestraion@localhost";
}
