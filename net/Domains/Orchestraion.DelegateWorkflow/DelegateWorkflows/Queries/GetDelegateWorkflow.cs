using Orchestraion.DelegateWorkflow.Content;
using Marten;
using Microsoft.AspNetCore.Mvc;

namespace Orchestraion.DelegateWorkflow.Queries;

public static class GetDelegateWorkflowHandler
{
    [WolverineQuery("/get-delegate-workflow/{id}")]
    public static Task<GetDelegateWorkflowApi.Response> Get(
        Guid id,
        IQuerySession session,
        [FromServices] DelegateWorkflowResolver resolver,
        CancellationToken cancellationToken
    ) => Handle(new GetDelegateWorkflowApi.Query { Id = id }, session, resolver, cancellationToken);

    [WolverineQuery("/get-delegate-workflow/{id}/{versionRef}")]
    public static Task<GetDelegateWorkflowApi.Response> GetVersion(
        Guid id,
        string versionRef,
        IQuerySession session,
        [FromServices] DelegateWorkflowResolver resolver,
        CancellationToken cancellationToken
    ) =>
        Handle(
            new GetDelegateWorkflowApi.Query { Id = id, Ref = versionRef },
            session,
            resolver,
            cancellationToken
        );

    public static async Task<GetDelegateWorkflowApi.Response> Handle(
        GetDelegateWorkflowApi.Query query,
        IQuerySession session,
        DelegateWorkflowResolver resolver,
        CancellationToken cancellationToken
    )
    {
        var resolved = await resolver.Resolve(session, query.Id, query.Ref, cancellationToken);
        return new GetDelegateWorkflowApi.Response
        {
            Id = resolved.Id,
            Name = resolved.Name,
            Version = resolved.Version,
            Nodes = resolved.Nodes,
            Connections = resolved.Connections,
            CommitSha = resolved.CommitSha,
            VersionId = resolved.VersionId,
            IsPublished = resolved.IsPublished,
            Source = resolved.Source,
        };
    }
}
