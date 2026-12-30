using Orchestraion.DelegateWorkflow.Projections;
using Marten;

namespace Orchestraion.DelegateWorkflow.Content;

public sealed class DelegateWorkflowResolver(DelegateWorkflowContentStore store)
{
    public const string Published = "published";
    public const string Head = "head";

    /// <summary>
    /// Resolves <paramref name="reference"/> (<c>published</c>, <c>head</c>, version id, version number,
    /// or commit SHA prefix). The default is the published version, falling back to head.
    /// </summary>
    public async Task<ResolvedDelegateWorkflow> Resolve(
        IQuerySession session,
        Guid id,
        string? reference = null,
        CancellationToken cancellationToken = default
    )
    {
        var view = await Load(session, id);
        var versionId = await ResolveVersionId(session, view, reference);
        return await Load(session, view, versionId, cancellationToken);
    }

    /// <summary>Resolves the published version; throws when none is published.</summary>
    public async Task<ResolvedDelegateWorkflow> ResolvePublished(
        IQuerySession session,
        Guid id,
        CancellationToken cancellationToken = default
    )
    {
        var view = await Load(session, id);
        if (view.PublishedVersionId is not { } publishedId)
        {
            throw new CommandValidationException(
                $"Delegate workflow {id} has no published version; publish a version before running it."
            );
        }

        return await Load(session, view, publishedId, cancellationToken);
    }

    static async Task<DelegateWorkflowView.Model> Load(IQuerySession session, Guid id)
    {
        var view = await session.LoadAsync<DelegateWorkflowView.Model>(id);
        if (view is null || view.IsDeleted)
        {
            throw new NotFoundException($"Delegate workflow {id} not found.");
        }

        return view;
    }

    async Task<ResolvedDelegateWorkflow> Load(
        IQuerySession session,
        DelegateWorkflowView.Model view,
        Guid versionId,
        CancellationToken cancellationToken
    )
    {
        var version =
            await session.LoadAsync<DelegateWorkflowVersionView.Model>(versionId, cancellationToken)
            ?? throw new NotFoundException(
                $"Delegate workflow {view.Id} version {versionId} not found."
            );
        var content = await store.Read(version.Source, version.CommitSha, cancellationToken);
        return new ResolvedDelegateWorkflow
        {
            Id = view.Id,
            Name = content.Name,
            Version = version.Sequence,
            VersionId = version.Id,
            CommitSha = version.CommitSha,
            IsPublished = view.PublishedVersionId == version.Id,
            Source = version.Source,
            Nodes = content.Nodes,
            Connections = content.Connections,
        };
    }

    static async Task<Guid> ResolveVersionId(
        IQuerySession session,
        DelegateWorkflowView.Model view,
        string? reference
    )
    {
        reference = reference?.Trim();
        var found = reference switch
        {
            null or "" or Published => view.PublishedVersionId ?? view.HeadVersionId,
            Head => view.HeadVersionId,
            _ => await FindVersion(session, view.Id, reference),
        };

        return found
            ?? throw new NotFoundException(
                $"Delegate workflow {view.Id} has no version matching '{reference ?? Published}'."
            );
    }

    static async Task<Guid?> FindVersion(IQuerySession session, Guid id, string reference)
    {
        if (Guid.TryParse(reference, out var versionId))
        {
            var byId = await session.LoadAsync<DelegateWorkflowVersionView.Model>(versionId);
            return byId?.DelegateWorkflowId == id ? byId.Id : null;
        }

        var versions = await session
            .Query<DelegateWorkflowVersionView.Model>()
            .Where(x => x.DelegateWorkflowId == id)
            .ToListAsync();

        if (long.TryParse(reference, out var sequence) && reference.Length < 7)
        {
            return versions.FirstOrDefault(x => x.Sequence == sequence)?.Id;
        }

        var matches = versions
            .Where(x => x.CommitSha.StartsWith(reference, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return matches.Count == 1 ? matches[0].Id : null;
    }
}
