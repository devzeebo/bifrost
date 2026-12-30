using Orchestraion.Workflows.Content;
using Orchestraion.Workflows.Contracts;
using Marten;
using Microsoft.AspNetCore.Mvc;

namespace Orchestraion.Workflows.Queries;

public static class GetWorkflowHandler
{
    [WolverineQuery("/get-workflow/{id}")]
    public static Task<GetWorkflowApi.Response> Get(
        Guid id,
        IQuerySession session,
        [FromServices] WorkflowResolver resolver,
        CancellationToken cancellationToken
    ) => Handle(new GetWorkflowApi.Query { Id = id }, session, resolver, cancellationToken);

    [WolverineQuery("/get-workflow/{id}/{versionRef}")]
    public static Task<GetWorkflowApi.Response> GetVersion(
        Guid id,
        string versionRef,
        IQuerySession session,
        [FromServices] WorkflowResolver resolver,
        CancellationToken cancellationToken
    ) =>
        Handle(
            new GetWorkflowApi.Query { Id = id, Ref = versionRef },
            session,
            resolver,
            cancellationToken
        );

    public static async Task<GetWorkflowApi.Response> Handle(
        GetWorkflowApi.Query query,
        IQuerySession session,
        WorkflowResolver resolver,
        CancellationToken cancellationToken
    )
    {
        var workflow = await resolver.Resolve(session, query.Id, query.Ref, cancellationToken);
        return new GetWorkflowApi.Response
        {
            Id = workflow.Id,
            Name = workflow.Name,
            Version = workflow.Version,
            Nodes = workflow.Nodes,
            Connections = workflow.Connections,
            CommitSha = workflow.CommitSha,
            VersionId = workflow.VersionId,
            IsPublished = workflow.IsPublished,
            Source = workflow.Source,
        };
    }
}
