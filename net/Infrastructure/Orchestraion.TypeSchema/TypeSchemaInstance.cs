using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace Orchestraion.TypeSchema;

/// <summary>Which JSON shapes a <c>Repository</c> type accepts.</summary>
public enum RepositoryForm
{
    /// <summary>Runtime object <c>{ id, name, url, defaultBranch }</c>.</summary>
    Expanded,

    /// <summary>Stored work-item data: the registered repository UUID string.</summary>
    Id,

    /// <summary>Either the UUID string or the runtime object.</summary>
    Either,
}

/// <summary>Validates JSON instances against TypeScript type expressions.</summary>
public static class TypeSchemaInstance
{
    public static bool Satisfies(JsonNode? instance, string typescriptSchema) =>
        TryEvaluate(instance, typescriptSchema, out _);

    public static bool TryEvaluate(JsonNode? instance, string typescriptSchema, out string? detail) =>
        TryEvaluate(instance, typescriptSchema, RepositoryForm.Expanded, out detail);

    public static bool TryEvaluate(
        JsonNode? instance,
        string typescriptSchema,
        RepositoryForm repositoryForm,
        out string? detail
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typescriptSchema);

        JsonNode schema;
        try
        {
            var type = TypeParser.Parse(typescriptSchema);
            schema = JsonSchemaConverter.ToJsonSchema(
                repositoryForm == RepositoryForm.Expanded ? type : RewriteRepositories(type, repositoryForm)
            );
        }
        catch (Exception ex) when (ex is TypeSchemaException or JsonException)
        {
            detail = $"invalid input type '{typescriptSchema}': {ex.Message}";
            return false;
        }

        if (schema is JsonValue value && value.TryGetValue<bool>(out var allowAll))
        {
            detail = allowAll ? null : $"does not satisfy type '{typescriptSchema}'";
            return allowAll;
        }

        // Avoid process-wide JsonSchema.Net registry collisions across schemas with $id.
        // Strip only top-level $id/$anchor (same as PortSchemaCompatibility.WithoutRegistryIds).
        var text = WithoutRegistryIds(schema).ToJsonString();
        var jsonSchema = JsonSchema.FromText(text);
        var element = JsonSerializer.SerializeToElement(
            instance ?? JsonValue.Create((string?)null)!
        );
        var result = jsonSchema.Evaluate(
            element,
            new EvaluationOptions { OutputFormat = OutputFormat.List }
        );
        if (result.IsValid)
        {
            detail = null;
            return true;
        }

        var evaluation = FormatEvaluationDetail(result);
        detail = string.IsNullOrWhiteSpace(evaluation)
            ? $"does not satisfy type '{typescriptSchema}'"
            : $"{evaluation} (type '{typescriptSchema}')";
        return false;
    }

    static TypeNode RewriteRepositories(TypeNode type, RepositoryForm form) =>
        type switch
        {
            RepositoryType => form == RepositoryForm.Id
                ? new PrimitiveType("string")
                : new UnionType([new PrimitiveType("string"), type]),
            UnionType u => new UnionType(u.Members.Select(m => RewriteRepositories(m, form)).ToList()),
            ArrayType a => new ArrayType(RewriteRepositories(a.Element, form)),
            TupleType t => new TupleType(t.Elements.Select(e => RewriteRepositories(e, form)).ToList()),
            RecordType r => new RecordType(RewriteRepositories(r.Value, form)),
            DocumentedType d => d with { Type = RewriteRepositories(d.Type, form) },
            ObjectType o => new ObjectType(
                o.Properties.Select(p => p with { Type = RewriteRepositories(p.Type, form) }).ToList(),
                o.IndexSignature is null ? null : RewriteRepositories(o.IndexSignature, form)
            ),
            _ => type,
        };

    static JsonNode WithoutRegistryIds(JsonNode schema)
    {
        var clone = schema.DeepClone()!;
        if (clone is JsonObject obj)
        {
            obj.Remove("$id");
            obj.Remove("$anchor");
        }

        return clone;
    }

    static string FormatEvaluationDetail(EvaluationResults result)
    {
        var parts = new List<string>();
        CollectDetails(result, parts);
        return parts.Count == 0
            ? "instance does not satisfy schema"
            : string.Join("; ", parts.Take(5));
    }

    static void CollectDetails(EvaluationResults result, List<string> parts)
    {
        if (result.Errors is { Count: > 0 })
        {
            foreach (var error in result.Errors.Values.Take(5))
            {
                if (!string.IsNullOrWhiteSpace(error))
                {
                    parts.Add(error);
                }
            }
        }

        if (result.Details is null)
        {
            return;
        }

        foreach (var child in result.Details)
        {
            if (!child.IsValid)
            {
                CollectDetails(child, parts);
            }
        }
    }
}
