using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Projects.Contracts;
using Orchestraion.TypeSchema;

namespace Orchestraion.Workflows.Execution;

/// <summary>
/// Replaces stored <see cref="RepositoryType"/> UUID strings with the registered repository object
/// <c>{ id, name, url, defaultBranch }</c>. Ledger data stays as UUIDs; callers expand clones for
/// validation and work-item-input outputs.
/// </summary>
public static class RepositoryInputExpansion
{
    public static async Task<JsonNode?> Expand(
        JsonNode? data,
        string typescriptSchema,
        IOrchestraionBus bus,
        CancellationToken cancellationToken = default
    )
    {
        TypeNode schema;
        try
        {
            schema = TypeParser.Parse(typescriptSchema);
        }
        catch (TypeSchemaException ex)
        {
            throw new CommandValidationException($"invalid input type '{typescriptSchema}': {ex.Message}");
        }

        return await ExpandNode(data?.DeepClone(), schema, bus, cancellationToken).ConfigureAwait(false);
    }

    static async Task<JsonNode?> ExpandNode(
        JsonNode? data,
        TypeNode schema,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        switch (schema)
        {
            case RepositoryType:
                return await ExpandRepository(data, bus, cancellationToken).ConfigureAwait(false);
            case ObjectType objectType:
                return await ExpandObject(data, objectType, bus, cancellationToken).ConfigureAwait(false);
            case ArrayType arrayType:
                return await ExpandArray(data, arrayType, bus, cancellationToken).ConfigureAwait(false);
            case UnionType unionType:
                return await ExpandUnion(data, unionType, bus, cancellationToken).ConfigureAwait(false);
            case TupleType tupleType:
                return await ExpandTuple(data, tupleType, bus, cancellationToken).ConfigureAwait(false);
            case RecordType recordType:
                return await ExpandRecord(data, recordType, bus, cancellationToken).ConfigureAwait(false);
            default:
                return data;
        }
    }

    static async Task<JsonNode?> ExpandRepository(
        JsonNode? data,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        if (data is null || (data is JsonValue nullValue && nullValue.GetValueKind() == System.Text.Json.JsonValueKind.Null))
        {
            throw new CommandValidationException("Repository is required.");
        }

        if (data is not JsonValue value || !value.TryGetValue<string>(out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            throw new CommandValidationException("Repository must be a registered repository id.");
        }

        if (!Guid.TryParse(raw.Trim(), out var repositoryId))
        {
            throw new CommandValidationException($"Repository id '{raw}' is not a valid UUID.");
        }

        GetRepositoryApi.Response repository;
        try
        {
            repository = await bus.Request<GetRepositoryApi.Query, GetRepositoryApi.Response>(
                    new GetRepositoryApi.Query { Id = repositoryId },
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            throw new CommandValidationException($"Repository {repositoryId} does not exist.");
        }
        catch (Exception ex) when (ex is not CommandValidationException and not OperationCanceledException)
        {
            throw new CommandValidationException(
                $"Could not resolve repository {repositoryId}: {ex.Message}"
            );
        }

        return new JsonObject
        {
            ["id"] = repository.Id.ToString("D"),
            ["name"] = repository.Name,
            ["url"] = repository.Url,
            ["defaultBranch"] = repository.DefaultBranch,
        };
    }

    static async Task<JsonNode?> ExpandObject(
        JsonNode? data,
        ObjectType schema,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        if (data is not JsonObject obj)
        {
            return data;
        }

        foreach (var property in schema.Properties)
        {
            if (!obj.TryGetPropertyValue(property.Name, out var child) || child is null)
            {
                continue;
            }

            obj[property.Name] = await ExpandNode(child, property.Type, bus, cancellationToken)
                .ConfigureAwait(false);
        }

        return obj;
    }

    static async Task<JsonNode?> ExpandArray(
        JsonNode? data,
        ArrayType schema,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        if (data is not JsonArray array)
        {
            return data;
        }

        for (var i = 0; i < array.Count; i++)
        {
            array[i] = await ExpandNode(array[i], schema.Element, bus, cancellationToken)
                .ConfigureAwait(false);
        }

        return array;
    }

    static async Task<JsonNode?> ExpandTuple(
        JsonNode? data,
        TupleType schema,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        if (data is not JsonArray array)
        {
            return data;
        }

        var count = Math.Min(array.Count, schema.Elements.Count);
        for (var i = 0; i < count; i++)
        {
            array[i] = await ExpandNode(array[i], schema.Elements[i], bus, cancellationToken)
                .ConfigureAwait(false);
        }

        return array;
    }

    static async Task<JsonNode?> ExpandRecord(
        JsonNode? data,
        RecordType schema,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        if (data is not JsonObject obj)
        {
            return data;
        }

        foreach (var property in obj.ToList())
        {
            obj[property.Key] = await ExpandNode(property.Value, schema.Value, bus, cancellationToken)
                .ConfigureAwait(false);
        }

        return obj;
    }

    static async Task<JsonNode?> ExpandUnion(
        JsonNode? data,
        UnionType schema,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        var nonNull = schema.Members.Where(member => member is not NullType).ToList();
        var hasNull = nonNull.Count < schema.Members.Count;
        if (hasNull && IsJsonNull(data))
        {
            return data;
        }

        if (nonNull.Count == 1)
        {
            return await ExpandNode(data, nonNull[0], bus, cancellationToken).ConfigureAwait(false);
        }

        // Prefer expanding a Repository arm when the value looks like a UUID string.
        if (
            data is JsonValue value
            && value.TryGetValue<string>(out var raw)
            && Guid.TryParse(raw, out _)
            && nonNull.OfType<RepositoryType>().FirstOrDefault() is { } repositoryArm
        )
        {
            return await ExpandNode(data, repositoryArm, bus, cancellationToken).ConfigureAwait(false);
        }

        foreach (var arm in nonNull)
        {
            if (arm is RepositoryType or ObjectType or ArrayType or TupleType or RecordType or UnionType)
            {
                return await ExpandNode(data, arm, bus, cancellationToken).ConfigureAwait(false);
            }
        }

        return data;
    }

    static bool IsJsonNull(JsonNode? data) =>
        data is null
        || (
            data is JsonValue value
            && value.GetValueKind() == System.Text.Json.JsonValueKind.Null
        );
}
