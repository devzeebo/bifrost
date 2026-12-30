using Orchestraion.MessageBus;
using Orchestraion.Projects.Contracts;

namespace Orchestraion.DelegateWorkflow.Content;

/// <summary>Resolves a <see cref="DelegateWorkflowSourceRef.RepositoryId"/> against the Projects domain.</summary>
public static class RepositoryReferenceResolver
{
    public static async Task<DelegateWorkflowSourceRef> Resolve(
        DelegateWorkflowSourceRef source,
        IOrchestraionBus bus,
        CancellationToken cancellationToken = default
    )
    {
        if (source.RepositoryId is not { } repositoryId)
        {
            return source;
        }

        GetRepositoryApi.Response repository;
        try
        {
            repository = await bus.Request<GetRepositoryApi.Query, GetRepositoryApi.Response>(
                new GetRepositoryApi.Query { Id = repositoryId },
                cancellationToken
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            throw new CommandValidationException($"Repository {repositoryId} does not exist.");
        }

        return source with
        {
            Repository = repository.Url,
            Ref = source.IsRefSpecified ? source.Ref : repository.DefaultBranch,
        };
    }
}
