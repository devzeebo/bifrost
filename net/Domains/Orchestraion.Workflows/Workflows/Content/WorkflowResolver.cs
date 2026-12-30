using Orchestraion.Workflows.Projections;
using Marten;

namespace Orchestraion.Workflows.Content;

public sealed class WorkflowResolver(WorkflowContentStore store)
{
    public const string Published = "published";
    public const string Head = "head";

    /// <summary>
    /// Resolves <paramref name="reference"/> (<c>published</c>, <c>head</c>, version id, version number,
    /// or commit SHA prefix) to a workflow version with content. The default is the published version,
    /// falling back to head when nothing has been published.
    /// </summary>
    public async Task<ResolvedWorkflow> Resolve(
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
    public async Task<ResolvedWorkflow> ResolvePublished(
        IQuerySession session,
        Guid id,
        CancellationToken cancellationToken = default
    )
    {
        var view = await Load(session, id);

        if (view.PublishedVersionId is not { } publishedId)
        {
            throw new CommandValidationException(
                $"Workflow {id} has no published version; publish a version before running it."
            );
        }

        return await Load(session, view, publishedId, cancellationToken);
    }

    static async Task<WorkflowView.Model> Load(IQuerySession session, Guid id)
    {
        var view = await session.LoadAsync<WorkflowView.Model>(id);
        if (view is null || view.IsDeleted)
        {
            throw new NotFoundException($"Workflow {id} not found.");
        }

        return view;
    }

    async Task<ResolvedWorkflow> Load(
        IQuerySession session,
        WorkflowView.Model view,
        Guid versionId,
        CancellationToken cancellationToken
    )
    {
        var version =
            await session.LoadAsync<WorkflowVersionView.Model>(versionId, cancellationToken)
            ?? throw new NotFoundException($"Workflow {view.Id} version {versionId} not found.");
        var content = await store.Read(version.Source, version.CommitSha, cancellationToken);
        return new ResolvedWorkflow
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
        WorkflowView.Model view,
        string? reference
    )
    {
        reference = reference?.Trim();
        Guid? found;
        switch (reference)
        {
            case null or "" or Published:
                found = view.PublishedVersionId ?? view.HeadVersionId;
                break;
            case Head:
                found = view.HeadVersionId;
                break;
            default:
                found = await FindVersion(session, view.Id, reference);
                break;
        }

        return found
            ?? throw new NotFoundException(
                $"Workflow {view.Id} has no version matching '{reference ?? Published}'."
            );
    }

    static async Task<Guid?> FindVersion(IQuerySession session, Guid workflowId, string reference)
    {
        if (Guid.TryParse(reference, out var versionId))
        {
            var byId = await session.LoadAsync<WorkflowVersionView.Model>(versionId);
            return byId?.WorkflowId == workflowId ? byId.Id : null;
        }

        var versions = await session
            .Query<WorkflowVersionView.Model>()
            .Where(x => x.WorkflowId == workflowId)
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
