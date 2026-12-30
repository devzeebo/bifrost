using Orchestraion.Secrets.Projections;
using Marten;

namespace Orchestraion.Secrets.Queries;

public static class GetSecretHandler
{
    [WolverineQuery("/get-secret/{id}")]
    public static Task<GetSecretApi.Response> Get(Guid id, IQuerySession session) =>
        Handle(new GetSecretApi.Query { Id = id }, session);

    public static async Task<GetSecretApi.Response> Handle(
        GetSecretApi.Query query,
        IQuerySession session
    )
    {
        var item = await session.LoadAsync<SecretView.Model>(query.Id);
        if (item is null || item.IsDeleted)
        {
            throw new NotFoundException($"Secret {query.Id} not found.");
        }

        return new GetSecretApi.Response
        {
            Id = item.Id,
            Name = item.Name,
            ProjectId = item.ProjectId,
            CreatedAt = item.CreatedAt,
            UpdatedAt = item.UpdatedAt,
        };
    }
}
