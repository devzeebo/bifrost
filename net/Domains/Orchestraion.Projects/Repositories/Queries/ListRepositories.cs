using Orchestraion.Repositories.Projections;
using Marten;

namespace Orchestraion.Repositories.Queries;

public static class ListRepositoriesHandler
{
    [WolverineQuery("/list-repositories")]
    public static async Task<ListRepositoriesApi.Response> Handle(
        ListRepositoriesApi.Query query,
        IQuerySession session
    )
    {
        var items = await session
            .Query<RepositoryIndex.Model>()
            .Where(x => !x.IsRemoved)
            .ToListAsync();
        return new ListRepositoriesApi.Response
        {
            Items =
            [
                .. items
                    .OrderBy(x => x.Name)
                    .Select(x => new ListRepositoriesApi.Response.Item
                    {
                        Id = x.Id,
                        Name = x.Name,
                        Url = x.Url,
                        DefaultBranch = x.DefaultBranch,
                    }),
            ],
        };
    }
}
