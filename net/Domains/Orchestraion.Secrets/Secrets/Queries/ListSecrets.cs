using Orchestraion.Secrets.Projections;
using Marten;

namespace Orchestraion.Secrets.Queries;

public static class ListSecretsHandler
{
    [WolverineQuery("/list-secrets")]
    public static async Task<ListSecretsApi.Response> Handle(
        ListSecretsApi.Query query,
        IQuerySession session
    )
    {
        var items = await session.Query<SecretIndex.Model>().ToListAsync();
        return new ListSecretsApi.Response
        {
            Items =
            [
                .. items
                    .Where(x => !x.IsDeleted && x.ProjectId == query.ProjectId)
                    .OrderBy(x => x.Name)
                    .Select(x => new ListSecretsApi.Response.Item
                    {
                        Id = x.Id,
                        Name = x.Name,
                        ProjectId = x.ProjectId,
                        CreatedAt = x.CreatedAt,
                        UpdatedAt = x.UpdatedAt,
                    }),
            ],
        };
    }
}
