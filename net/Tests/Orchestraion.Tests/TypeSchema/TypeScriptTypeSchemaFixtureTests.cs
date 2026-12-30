using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.TypeSchema;
using Shouldly;

namespace Orchestraion.Tests.TypeSchema;

public class TypeScriptTypeSchemaFixtureTests
{
    static readonly string FixturesDir = FindFixturesDir();

    public static IEnumerable<object[]> FixtureFiles() =>
        Directory
            .EnumerateFiles(FixturesDir, "*.json")
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path => new object[] { path });

    [Theory]
    [MemberData(nameof(FixtureFiles))]
    public void fixture_round_trips_typescript_and_json_schema(string path)
    {
        var doc = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var typescript = doc["typescript"]!.GetValue<string>();
        var expectedJsonSchema = doc["jsonSchema"]!.DeepClone()!;

        var normalized = TypeScriptTypeSchema.Normalize(typescript);
        normalized.ShouldBe(typescript);
        var converted = TypeScriptTypeSchema.ToJsonSchema(typescript);
        JsonNode.DeepEquals(converted, expectedJsonSchema).ShouldBeTrue(
            $"ToJsonSchema mismatch for {Path.GetFileName(path)}: {converted}"
        );

        var fromJson = TypeScriptTypeSchema.FromJsonSchema(expectedJsonSchema);
        fromJson.ShouldBe(normalized);

        var roundTrip = TypeScriptTypeSchema.ToJsonSchema(fromJson);
        JsonNode.DeepEquals(roundTrip, expectedJsonSchema).ShouldBeTrue(
            $"Round-trip mismatch for {Path.GetFileName(path)}"
        );
    }

    [Fact]
    public void pretty_prints_object_properties_on_separate_lines()
    {
        TypeScriptTypeSchema
            .Normalize("{ title: string; count?: number }")
            .ShouldBe("{title:string;count?:number}");
        TypeScriptTypeSchema
            .Pretty("{ title: string; count?: number }")
            .ShouldBe(
                """
                {
                  title: string;
                  count?: number;
                }
                """
            );
    }

    [Fact]
    public void coerce_migrates_legacy_json_schema_boolean()
    {
        TypeScriptTypeSchema.CoerceToTypeScript(JsonValue.Create(true)).ShouldBe("unknown");
        TypeScriptTypeSchema.CoerceToTypeScript(JsonValue.Create(false)).ShouldBe("never");
    }

    [Fact]
    public void coerce_migrates_legacy_json_schema_object()
    {
        TypeScriptTypeSchema
            .CoerceToTypeScript(new JsonObject { ["type"] = "string" })
            .ShouldBe("string");
    }

    static string FindFixturesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "lib", "type-schema", "fixtures");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate lib/type-schema/fixtures");
    }
}
