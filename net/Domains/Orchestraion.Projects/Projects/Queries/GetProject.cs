using Orchestraion.Projects.Projections;
using Marten;

namespace Orchestraion.Projects.Queries;

public static class GetProjectHandler
{
    [WolverineQuery("/get-project/{id}")]
    public static Task<GetProjectApi.Response> Get(Guid id, IQuerySession session) =>
        Handle(new GetProjectApi.Query { Id = id }, session);

    public static async Task<GetProjectApi.Response> Handle(
        GetProjectApi.Query query,
        IQuerySession session
    )
    {
        var item =
            await session.LoadAsync<ProjectView.Model>(query.Id)
            ?? throw new NotFoundException($"Project {query.Id} not found.");

        return new GetProjectApi.Response
        {
            Id = item.Id,
            Name = item.Name,
            Description = item.Description,
            IsArchived = item.IsArchived,
            RepositoryIds = item.RepositoryIds,
        };
    }
}
