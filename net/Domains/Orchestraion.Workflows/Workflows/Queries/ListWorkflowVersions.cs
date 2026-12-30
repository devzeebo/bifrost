using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Projections;
using Marten;

namespace Orchestraion.Workflows.Queries;

public static class ListWorkflowVersionsHandler
{
    [WolverineQuery("/list-workflow-versions/{id}")]
    public static Task<ListWorkflowVersionsApi.Response> Get(Guid id, IQuerySession session) =>
        Handle(new ListWorkflowVersionsApi.Query { Id = id }, session);

    public static async Task<ListWorkflowVersionsApi.Response> Handle(
        ListWorkflowVersionsApi.Query query,
        IQuerySession session
    )
    {
        var workflow = await session.LoadAsync<WorkflowView.Model>(query.Id);
        if (workflow is null || workflow.IsDeleted)
        {
            throw new NotFoundException($"Workflow {query.Id} not found.");
        }

        var versions = await session
            .Query<WorkflowVersionView.Model>()
            .Where(x => x.WorkflowId == query.Id)
            .ToListAsync();

        return new ListWorkflowVersionsApi.Response
        {
            Id = workflow.Id,
            Source = workflow.Source,
            Items =
            [
                .. versions
                    .OrderByDescending(x => x.Sequence)
                    .Select(x => new ListWorkflowVersionsApi.Response.Item
                    {
                        VersionId = x.Id,
                        Version = x.Sequence,
                        CommitSha = x.CommitSha,
                        Name = x.Name,
                        Message = x.Message,
                        Author = x.Author,
                        CommittedAt = x.CommittedAt,
                        IsPublished = workflow.PublishedVersionId == x.Id,
                        IsHead = workflow.HeadVersionId == x.Id,
                    }),
            ],
        };
    }
}
