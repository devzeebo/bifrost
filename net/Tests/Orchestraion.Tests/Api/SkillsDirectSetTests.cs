extern alias Skills;

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Orchestraion.Skills.Contracts;
using Shouldly;

namespace Orchestraion.Tests.Api;

[Collection("skills")]
public class SkillsDirectSetTests
{
    readonly SkillsApiFactory _factory;
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public SkillsDirectSetTests(SkillsApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task direct_set_on_fresh_capability_lands_as_current_version_and_publishes()
    {
        var client = _factory.CreateClient();
        var id = await CreateCapability(client, "Direct set ask");

        (
            await Post(client, "/set-skill-text", new { id, markdown = "# Skill\n\nDirect." })
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var detail = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        detail.ShouldNotBeNull();
        detail.SkillMarkdown.ShouldBe("# Skill\n\nDirect.");
        detail.CurrentSkillVersionId.ShouldNotBeNull();
        detail.HasUnsavedSkillDraft.ShouldBeFalse();
        detail.Criteria.ShouldBeEmpty();
        detail.Evals.ShouldBeEmpty();

        var versions = await Query<ListSkillVersionsApi.Response>(
            client,
            $"/list-skill-versions/{id}"
        );
        versions.ShouldNotBeNull();
        versions.Items.Count.ShouldBe(1);
        versions.Items[0].VersionId.ShouldBe(detail.CurrentSkillVersionId!.Value);

        var version = await Query<GetSkillVersionApi.Response>(
            client,
            $"/get-skill-version/{id}/{versions.Items[0].VersionId}"
        );
        version.ShouldNotBeNull();
        version.Snapshot.Markdown.ShouldBe("# Skill\n\nDirect.");

        (await Post(client, "/publish-skill", new { id })).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        var published = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        published.ShouldNotBeNull();
        published.HasPublishedSkill.ShouldBeTrue();
        published.PublishedSkillVersionId.ShouldBe(detail.CurrentSkillVersionId);
        published.Criteria.ShouldBeEmpty();
    }

    [Fact]
    public async Task identical_direct_set_records_no_new_version()
    {
        var client = _factory.CreateClient();
        var id = await CreateCapability(client, "Idempotent direct set");

        await SetSkillText(client, id, "# Skill\n\nSame.");
        await SetSkillText(client, id, "# Skill\n\nSame.");

        (await ListSkillVersions(client, id)).Items.Count.ShouldBe(1);
    }

    [Fact]
    public async Task repeated_direct_sets_make_sequential_versions_and_continue_after_restore()
    {
        var client = _factory.CreateClient();
        var id = await CreateCapability(client, "Repeated direct set");

        await SetSkillText(client, id, "# Skill\n\nv1.");
        await SetSkillText(client, id, "# Skill\n\nv2.");

        var versions = await ListSkillVersions(client, id);
        versions.Items.Count.ShouldBe(2);
        var v1 = versions.Items[1].VersionId;
        var v2 = versions.Items[0].VersionId;

        (
            await Post(client, "/restore-skill-version", new { id, versionId = v1 })
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var restored = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        restored.ShouldNotBeNull();
        restored.SkillMarkdown.ShouldBe("# Skill\n\nv1.");

        await SetSkillText(client, id, "# Skill\n\nv3.");

        versions = await ListSkillVersions(client, id);
        versions.Items.Count.ShouldBe(3);
        var current = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        current.ShouldNotBeNull();
        current.SkillMarkdown.ShouldBe("# Skill\n\nv3.");
        current.CurrentSkillVersionId.ShouldBe(versions.Items[0].VersionId);
        current.HasUnsavedSkillDraft.ShouldBeFalse();

        foreach (var (versionId, markdown) in new[] { (v1, "# Skill\n\nv1."), (v2, "# Skill\n\nv2.") })
        {
            var older = await Query<GetSkillVersionApi.Response>(
                client,
                $"/get-skill-version/{id}/{versionId}"
            );
            older.ShouldNotBeNull();
            older.Snapshot.Markdown.ShouldBe(markdown);
        }
    }

    [Fact]
    public async Task direct_set_leaves_layers_and_pending_proposals_untouched()
    {
        var client = _factory.CreateClient();
        var id = await CreateCapability(client, "Layers stay put");

        var add = await PostJson<PostCapabilityChatMessageApi.Response>(
            client,
            "/post-capability-chat-message",
            new { id, message = "add criterion: Layers stay put" }
        );
        add.ShouldNotBeNull();
        (
            await PostJson<ApplyCapabilityProposalApi.Response>(
                client,
                "/apply-capability-proposal",
                new { id, proposalId = add.Proposal!.Id }
            )
        ).ShouldNotBeNull();

        var pending = await PostJson<PostCapabilityChatMessageApi.Response>(
            client,
            "/post-capability-chat-message",
            new { id, message = "reword ask: Layers stay put, reworded" }
        );
        pending.ShouldNotBeNull();
        pending.Proposal.ShouldNotBeNull();

        var before = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        var chatBefore = await Query<GetCapabilityChatApi.Response>(
            client,
            $"/get-capability-chat/{id}"
        );
        var capabilityVersionsBefore = await Query<ListCapabilityVersionsApi.Response>(
            client,
            $"/list-capability-versions/{id}"
        );
        before.ShouldNotBeNull();
        chatBefore.ShouldNotBeNull();
        capabilityVersionsBefore.ShouldNotBeNull();
        chatBefore.PendingProposals.ShouldContain(p => p.Id == pending.Proposal!.Id);

        await SetSkillText(client, id, "# Skill\n\nWritten directly.");

        var after = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        var chatAfter = await Query<GetCapabilityChatApi.Response>(
            client,
            $"/get-capability-chat/{id}"
        );
        var capabilityVersionsAfter = await Query<ListCapabilityVersionsApi.Response>(
            client,
            $"/list-capability-versions/{id}"
        );
        after.ShouldNotBeNull();
        chatAfter.ShouldNotBeNull();
        capabilityVersionsAfter.ShouldNotBeNull();

        after.Ask.ShouldBe(before.Ask);
        after.Criteria.Select(c => (c.Id, c.Statement)).ShouldBe(
            before.Criteria.Select(c => (c.Id, c.Statement))
        );
        after.Evals.Select(e => e.Id).ShouldBe(before.Evals.Select(e => e.Id));
        after.CurrentCapabilityVersionId.ShouldBe(before.CurrentCapabilityVersionId);
        after.HasUnsavedCapabilityDraft.ShouldBe(before.HasUnsavedCapabilityDraft);
        capabilityVersionsAfter
            .Items.Select(i => i.VersionId)
            .ShouldBe(capabilityVersionsBefore.Items.Select(i => i.VersionId));
        chatAfter
            .PendingProposals.Select(p => p.Id)
            .ShouldBe(chatBefore.PendingProposals.Select(p => p.Id));
        chatAfter.Messages.Count.ShouldBe(chatBefore.Messages.Count);

        // The conversational flow still works afterwards.
        var criterionId = after.Criteria[0].Id;
        var amended = await PostJson<AmendCapabilityCriterionApi.Response>(
            client,
            "/amend-capability-criterion",
            new { id, criterionId, statement = "Layers stay put, sharpened by hand" }
        );
        amended.ShouldNotBeNull();
        amended.Outcome.ShouldNotBe("Unchanged");
    }

    [Fact]
    public async Task direct_and_derived_versions_are_indistinguishable()
    {
        var client = _factory.CreateClient();
        var id = await CreateCapability(client, "Indistinguishable versions");

        (
            await Post(client, "/save-derived-skill", new { id, markdown = "# Skill\n\nDerived." })
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await SetSkillText(client, id, "# Skill\n\nDirect.");

        var versions = await ListSkillVersions(client, id);
        versions.Items.Count.ShouldBe(2);
        var direct = versions.Items[0];
        var derived = versions.Items[1];
        direct.DerivedAgainstCapabilityVersionId.ShouldBe(derived.DerivedAgainstCapabilityVersionId);
        direct.DerivedAgainstSuiteRunId.ShouldBe(derived.DerivedAgainstSuiteRunId);

        var compare = await Query<CompareSkillVersionsApi.Response>(
            client,
            $"/compare-skill-versions/{id}/{derived.VersionId}/{direct.VersionId}"
        );
        compare.ShouldNotBeNull();
        compare.Left.Snapshot.Markdown.ShouldBe("# Skill\n\nDerived.");
        compare.Right.Snapshot.Markdown.ShouldBe("# Skill\n\nDirect.");

        (await Post(client, "/publish-skill", new { id })).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );
        var detail = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        detail.ShouldNotBeNull();
        detail.PublishedSkillVersionId.ShouldBe(direct.VersionId);
    }

    [Fact]
    public async Task rejected_sets_leave_capability_and_versions_unchanged()
    {
        var client = _factory.CreateClient();
        var id = await CreateCapability(client, "Rejected direct set");
        await SetSkillText(client, id, "# Skill\n\nKept.");

        var before = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        before.ShouldNotBeNull();

        foreach (var markdown in new[] { "", "   \n" })
        {
            (
                await Post(client, "/set-skill-text", new { id, markdown })
            ).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (
            await Post(
                client,
                "/set-skill-text",
                new { id = Guid.NewGuid(), markdown = "# Skill\n\nNobody home." }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var after = await Query<GetCapabilityApi.Response>(client, $"/get-capability/{id}");
        after.ShouldNotBeNull();
        after.SkillMarkdown.ShouldBe(before.SkillMarkdown);
        after.CurrentSkillVersionId.ShouldBe(before.CurrentSkillVersionId);
        after.HasUnsavedSkillDraft.ShouldBe(before.HasUnsavedSkillDraft);
        (await ListSkillVersions(client, id)).Items.Count.ShouldBe(1);
    }

    static async Task SetSkillText(HttpClient client, Guid id, string markdown) =>
        (
            await Post(client, "/set-skill-text", new { id, markdown })
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

    static async Task<ListSkillVersionsApi.Response> ListSkillVersions(HttpClient client, Guid id)
    {
        var versions = await Query<ListSkillVersionsApi.Response>(
            client,
            $"/list-skill-versions/{id}"
        );
        versions.ShouldNotBeNull();
        return versions;
    }

    static async Task<Guid> CreateCapability(HttpClient client, string ask)
    {
        var id = Guid.NewGuid();
        (
            await Post(
                client,
                "/create-capability",
                new
                {
                    id,
                    name = $"Capability {id:N}"[..24],
                    ask,
                }
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return id;
    }

    static async Task<HttpResponseMessage> Post(HttpClient client, string path, object body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.BadRequest)
        {
            var content = await response.Content.ReadAsStringAsync();
            throw new Exception($"{(int)response.StatusCode} {path}: {content}");
        }

        return response;
    }

    static async Task<T?> PostJson<T>(HttpClient client, string path, object body)
    {
        var response = await Post(client, path, body);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions);
    }

    static async Task<T?> Query<T>(HttpClient client, string path)
    {
        var request = new HttpRequestMessage(new HttpMethod("QUERY"), path)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions);
    }
}
