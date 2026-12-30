using Orchestraion.Repositories.Projections;
using Marten;

namespace Orchestraion.Repositories.Queries;

public static class GetRepositoryHandler
{
    [WolverineQuery("/get-repository/{id}")]
    public static Task<GetRepositoryApi.Response> Get(Guid id, IQuerySession session) =>
        Handle(new GetRepositoryApi.Query { Id = id }, session);

    public static async Task<GetRepositoryApi.Response> Handle(
        GetRepositoryApi.Query query,
        IQuerySession session
    )
    {
        var item = await session.LoadAsync<RepositoryView.Model>(query.Id);
        if (item is null or { IsRemoved: true })
        {
            throw new NotFoundException($"Repository {query.Id} not found.");
        }

        var links = await session.LoadAsync<RepositoryProjects.Model>(query.Id);
        return new GetRepositoryApi.Response
        {
            Id = item.Id,
            Name = item.Name,
            Url = item.Url,
            DefaultBranch = item.DefaultBranch,
            ProjectIds = links?.ProjectIds ?? [],
        };
    }
}
