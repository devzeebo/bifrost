using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Skills.Contracts;

namespace Orchestraion.WorkerNode;

public sealed record SkillDocument(Guid CapabilityId, Guid VersionId, string Markdown);

public sealed record SkillRef(Guid CapabilityId, Guid? SkillVersionId);

public interface ISkillDocumentCache
{
    Task<SkillDocument> Get(
        SkillRef skillRef,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    );
}

public sealed class SkillDocumentCache : ISkillDocumentCache
{
    readonly ConcurrentDictionary<(Guid CapabilityId, Guid VersionId), SkillDocument> _cache =
        new();

    public async Task<SkillDocument> Get(
        SkillRef skillRef,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        Guid versionId;
        string markdown;

        if (skillRef.SkillVersionId is { } pinned)
        {
            versionId = pinned;
            if (_cache.TryGetValue((skillRef.CapabilityId, versionId), out var hit))
            {
                return hit;
            }

            var version = await bus.Request<GetSkillVersionApi.Query, GetSkillVersionApi.Response>(
                    new GetSkillVersionApi.Query
                    {
                        Id = skillRef.CapabilityId,
                        VersionId = versionId,
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);

            markdown = version.Snapshot.Markdown;
        }
        else
        {
            var capability = await bus.Request<GetCapabilityApi.Query, GetCapabilityApi.Response>(
                    new GetCapabilityApi.Query { Id = skillRef.CapabilityId },
                    cancellationToken
                )
                .ConfigureAwait(false);

            // Unpinned references run the last published version, never the latest draft.
            if (
                !capability.HasPublishedSkill
                || capability.PublishedSkillVersionId is not { } publishedVersion
            )
            {
                throw new InvalidOperationException(
                    $"skill '{skillRef.CapabilityId:D}' has no published skill"
                );
            }

            return await Get(
                    new SkillRef(skillRef.CapabilityId, publishedVersion),
                    bus,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        var document = new SkillDocument(skillRef.CapabilityId, versionId, markdown);
        _cache[(skillRef.CapabilityId, versionId)] = document;
        return document;
    }
}

public static class SkillRefReader
{
    /// <summary>
    /// Reads <c>node.spec.primarySkill</c>: the node's main prompt. Returns null when absent.
    /// </summary>
    public static SkillRef? ReadPrimarySkillFromNodeSpec(JsonNode? data)
    {
        var spec = NodeSpec(data);
        if (
            spec is null
            || !spec.TryGetPropertyValue("primarySkill", out var primaryNode)
            || primaryNode is null
        )
        {
            return null;
        }

        if (primaryNode is not JsonObject primary)
        {
            throw new InvalidOperationException("primary skill must be an object with capabilityId");
        }

        return ParseRef(primary);
    }

    public static IReadOnlyList<SkillRef> ReadFromNodeSpec(JsonNode? data)
    {
        var spec = NodeSpec(data);
        if (
            spec is null
            || !spec.TryGetPropertyValue("skills", out var skillsNode)
            || skillsNode is not JsonArray skills
        )
        {
            return [];
        }

        var result = new List<SkillRef>();
        foreach (var item in skills)
        {
            if (item is not JsonObject skill)
            {
                throw new InvalidOperationException("skill ref must be an object with capabilityId");
            }

            result.Add(ParseRef(skill));
        }

        return result;
    }

    static JsonObject? NodeSpec(JsonNode? data)
    {
        if (data is not JsonObject root)
        {
            return null;
        }

        if (
            !root.TryGetPropertyValue("node", out var nodeNode)
            || nodeNode is not JsonObject node
        )
        {
            return null;
        }

        if (
            !node.TryGetPropertyValue("spec", out var specNode)
            || specNode is not JsonObject spec
        )
        {
            return null;
        }

        return spec;
    }

    static SkillRef ParseRef(JsonObject skill)
    {
        if (
            !skill.TryGetPropertyValue("capabilityId", out var capabilityNode)
            || capabilityNode is null
            || capabilityNode.GetValueKind() != System.Text.Json.JsonValueKind.String
            || !Guid.TryParse(capabilityNode.GetValue<string>(), out var capabilityId)
        )
        {
            throw new InvalidOperationException("skill ref requires a GUID capabilityId");
        }

        Guid? versionId = null;
        if (
            skill.TryGetPropertyValue("skillVersionId", out var versionNode)
            && versionNode is not null
            && versionNode.GetValueKind() == System.Text.Json.JsonValueKind.String
        )
        {
            var raw = versionNode.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(raw))
            {
                if (!Guid.TryParse(raw, out var parsed))
                {
                    throw new InvalidOperationException(
                        $"skill ref skillVersionId '{raw}' is not a GUID"
                    );
                }

                versionId = parsed;
            }
        }

        return new SkillRef(capabilityId, versionId);
    }
}
