using Bifrost.Projects.Projections;
using Marten;

namespace Bifrost.Projects.Queries;

public static class ListProjectsHandler
{
    [WolverineQuery("/list-projects")]
    public static async Task<ListProjectsApi.Response> Handle(
        ListProjectsApi.Query query,
        IQuerySession session
    )
    {
        var items = await session.Query<ProjectIndex.Model>().ToListAsync();
        return new ListProjectsApi.Response
        {
            Items =
            [
                .. items
                    .Where(x => query.IncludeArchived || !x.IsArchived)
                    .OrderBy(x => x.Name)
                    .Select(x => new ListProjectsApi.Response.Item
                    {
                        Id = x.Id,
                        Name = x.Name,
                        Description = x.Description,
                        IsArchived = x.IsArchived,
                        RepositoryCount = x.RepositoryCount,
                    }),
            ],
        };
    }
}
