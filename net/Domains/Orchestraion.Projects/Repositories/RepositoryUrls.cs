using Orchestraion.Repositories.Projections;
using Marten;

namespace Orchestraion.Repositories;

static class RepositoryUrls
{
    /// <summary>Throws when another active repository already owns <paramref name="url"/>.</summary>
    public static async Task EnsureAvailable(IQuerySession session, string url, Guid repositoryId)
    {
        var existing = await session.LoadAsync<RepositoryByUrl.Model>(url);
        if (existing is { IsActive: true } && existing.RepositoryId != repositoryId)
        {
            throw new CommandValidationException(
                $"Repository URL '{url}' is already registered."
            );
        }
    }
}
