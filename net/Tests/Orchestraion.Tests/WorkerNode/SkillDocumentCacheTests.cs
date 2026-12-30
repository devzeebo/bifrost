using Orchestraion.MessageBus;
using Orchestraion.Skills.Contracts;
using Orchestraion.WorkerNode;
using Shouldly;

namespace Orchestraion.Tests.WorkerNode;

public class SkillDocumentCacheTests
{
    [Fact]
    public async Task caches_pinned_skill_version()
    {
        var capabilityId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var bus = new SkillsBus(capabilityId, versionId, "# Skill\n");
        var cache = new SkillDocumentCache();

        var first = await cache.Get(new SkillRef(capabilityId, versionId), bus, CancellationToken.None);
        var second = await cache.Get(new SkillRef(capabilityId, versionId), bus, CancellationToken.None);

        first.Markdown.ShouldBe("# Skill\n");
        second.Markdown.ShouldBe("# Skill\n");
        bus.VersionFetches.ShouldBe(1);
    }

    [Fact]
    public async Task resolves_last_published_skill_when_version_omitted()
    {
        var capabilityId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var bus = new SkillsBus(capabilityId, versionId, "# Published\n");
        var cache = new SkillDocumentCache();

        var document = await cache.Get(new SkillRef(capabilityId, null), bus, CancellationToken.None);

        document.VersionId.ShouldBe(versionId);
        document.Markdown.ShouldBe("# Published\n");
        bus.CapabilityFetches.ShouldBe(1);
        bus.VersionFetches.ShouldBe(1);
    }

    [Fact]
    public async Task unpinned_reference_ignores_newer_saved_draft()
    {
        var capabilityId = Guid.NewGuid();
        var publishedVersion = Guid.NewGuid();
        var draftVersion = Guid.NewGuid();
        var bus = new SkillsBus(
            capabilityId,
            publishedVersion,
            "# Published\n",
            draftVersionId: draftVersion
        );
        var cache = new SkillDocumentCache();

        var document = await cache.Get(new SkillRef(capabilityId, null), bus, CancellationToken.None);

        document.VersionId.ShouldBe(publishedVersion);
        document.Markdown.ShouldBe("# Published\n");
        bus.VersionFetches.ShouldBe(1);
    }

    [Fact]
    public async Task unpinned_reference_without_publish_fails()
    {
        var capabilityId = Guid.NewGuid();
        var bus = new SkillsBus(capabilityId, Guid.NewGuid(), "# Draft\n", published: false);
        var cache = new SkillDocumentCache();

        var ex = await Should.ThrowAsync<InvalidOperationException>(() =>
            cache.Get(new SkillRef(capabilityId, null), bus, CancellationToken.None)
        );

        ex.Message.ShouldContain("has no published skill");
        bus.VersionFetches.ShouldBe(0);
    }

    sealed class SkillsBus(
        Guid capabilityId,
        Guid versionId,
        string markdown,
        Guid? draftVersionId = null,
        bool published = true
    ) : IOrchestraionBus
    {
        public int VersionFetches { get; private set; }
        public int CapabilityFetches { get; private set; }

        public Task<TResponse> Request<TRequest, TResponse>(
            TRequest request,
            CancellationToken cancellationToken = default
        )
        {
            object response = request switch
            {
                GetSkillVersionApi.Query q when q.Id == capabilityId && q.VersionId == versionId =>
                    RecordVersion(),
                GetCapabilityApi.Query q when q.Id == capabilityId => RecordCapability(),
                _ => throw new NotSupportedException(request!.GetType().Name),
            };
            return Task.FromResult((TResponse)response);
        }

        public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        GetSkillVersionApi.Response RecordVersion()
        {
            VersionFetches++;
            return new GetSkillVersionApi.Response
            {
                VersionId = versionId,
                CapabilityId = capabilityId,
                RecordedAt = DateTimeOffset.UtcNow,
                Snapshot = new SkillVersionSnapshot
                {
                    Markdown = markdown,
                    DerivedAgainstCapabilityVersionId = Guid.NewGuid(),
                    DerivedAgainstSuiteRunId = null,
                },
            };
        }

        GetCapabilityApi.Response RecordCapability()
        {
            CapabilityFetches++;
            return new GetCapabilityApi.Response
            {
                Id = capabilityId,
                Name = "cap",
                Ask = "ask",
                Criteria = [],
                Evals = [],
                HasPublishedSkill = published,
                SkillMarkdown = "# Draft\n",
                CurrentSkillVersionId = draftVersionId ?? versionId,
                PublishedSkillVersionId = published ? versionId : null,
            };
        }
    }
}
