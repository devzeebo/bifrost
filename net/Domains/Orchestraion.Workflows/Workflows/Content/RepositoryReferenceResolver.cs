using Orchestraion.MessageBus;
using Orchestraion.Projects.Contracts;
using Orchestraion.Workflows.Contracts;

namespace Orchestraion.Workflows.Content;

/// <summary>Resolves a <see cref="WorkflowSourceRef.RepositoryId"/> against the Projects domain.</summary>
public static class RepositoryReferenceResolver
{
    /// <summary>
    /// Returns <paramref name="source"/> unchanged when it has no repository id; otherwise fills in the
    /// registered repository's URL (and its default branch when no ref was given).
    /// </summary>
    public static async Task<WorkflowSourceRef> Resolve(
        WorkflowSourceRef source,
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
