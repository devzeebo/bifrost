using System.Text.Json.Nodes;
using Orchestraion.TypeSchema;
using Shouldly;

namespace Orchestraion.Tests.TypeSchema;

public class TypeSchemaInstanceTests
{
    const string Schema = "{repository:Repository;mirrors?:Repository[]}";
    const string RepositoryId = "6f0c2a52-4d39-4bc1-9a0e-2f4f1a6b7c11";

    static JsonNode Expanded() =>
        new JsonObject
        {
            ["id"] = RepositoryId,
            ["name"] = "orchestraion",
            ["url"] = "git@github.com:org/orchestraion.git",
            ["defaultBranch"] = "main",
        };

    [Fact]
    public void expanded_form_rejects_a_repository_id()
    {
        TypeSchemaInstance
            .TryEvaluate(new JsonObject { ["repository"] = RepositoryId }, Schema, out _)
            .ShouldBeFalse();
    }

    [Fact]
    public void id_form_accepts_repository_ids_and_rejects_expanded_repositories()
    {
        var ids = new JsonObject { ["repository"] = RepositoryId, ["mirrors"] = new JsonArray(RepositoryId) };
        TypeSchemaInstance.TryEvaluate(ids, Schema, RepositoryForm.Id, out _).ShouldBeTrue();

        TypeSchemaInstance
            .TryEvaluate(new JsonObject { ["repository"] = Expanded() }, Schema, RepositoryForm.Id, out _)
            .ShouldBeFalse();
    }

    [Fact]
    public void either_form_accepts_both_shapes()
    {
        var mixed = new JsonObject { ["repository"] = RepositoryId, ["mirrors"] = new JsonArray(Expanded()) };
        TypeSchemaInstance.TryEvaluate(mixed, Schema, RepositoryForm.Either, out _).ShouldBeTrue();
    }
}
