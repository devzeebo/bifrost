using System.Text.Json.Nodes;

namespace Orchestraion.TypeSchema;

static class JsonSchemaConverter
{
    public static JsonNode ToJsonSchema(TypeNode type) =>
        type switch
        {
            UnknownType => JsonValue.Create(true)!,
            NeverType => JsonValue.Create(false)!,
            NullType => new JsonObject { ["const"] = null },
            PrimitiveType p => new JsonObject { ["type"] = p.Name },
            ObjectKeywordType => new JsonObject { ["type"] = "object" },
            LiteralType lit => new JsonObject { ["const"] = ToJsonValue(lit.Value) },
            UnionType u => UnionToJsonSchema(u.Members),
            ArrayType a => new JsonObject
            {
                ["type"] = "array",
                ["items"] = ToJsonSchema(a.Element),
            },
            TupleType t => new JsonObject
            {
                ["type"] = "array",
                ["prefixItems"] = new JsonArray(t.Elements.Select(ToJsonSchema).ToArray()),
            },
            RecordType r => new JsonObject
            {
                ["type"] = "object",
                ["additionalProperties"] = ToJsonSchema(r.Value),
            },
            RepositoryType => RepositoryToJsonSchema(),
            DocumentedType d => WithDescription(ToJsonSchema(d.Type), d.Description),
            ObjectType o => ObjectToJsonSchema(o),
            _ => throw new TypeSchemaException($"Unsupported type node '{type.GetType().Name}'."),
        };

    static JsonNode WithDescription(JsonNode schema, string? description)
    {
        if (description is null)
        {
            return schema;
        }

        if (schema is JsonValue value && value.TryGetValue<bool>(out var flag))
        {
            if (!flag)
            {
                return schema;
            }

            return new JsonObject { ["description"] = description };
        }

        if (schema is JsonObject obj)
        {
            var clone = obj.DeepClone()!.AsObject();
            clone["description"] = description;
            return clone;
        }

        return schema;
    }

    static JsonNode RepositoryToJsonSchema() =>
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["id"] = new JsonObject { ["type"] = "string" },
                ["name"] = new JsonObject { ["type"] = "string" },
                ["url"] = new JsonObject { ["type"] = "string" },
                ["defaultBranch"] = new JsonObject { ["type"] = "string" },
            },
            ["required"] = new JsonArray(
                JsonValue.Create("id"),
                JsonValue.Create("name"),
                JsonValue.Create("url"),
                JsonValue.Create("defaultBranch")
            ),
            ["additionalProperties"] = false,
        };

    static JsonNode UnionToJsonSchema(IReadOnlyList<TypeNode> members)
    {
        var schemas = members.Select(ToJsonSchema).ToList();
        var nullOnly = schemas.Where(IsNullConstSchema).ToList();
        var nonNull = schemas.Where(s => !IsNullConstSchema(s)).ToList();

        if (nullOnly.Count == 1 && nonNull.Count == 1 && nonNull[0] is JsonObject other)
        {
            if (
                other.Count == 1
                && other.TryGetPropertyValue("type", out var typeNode)
                && typeNode is JsonValue typeValue
                && typeValue.TryGetValue<string>(out var typeName)
            )
            {
                return new JsonObject
                {
                    ["type"] = new JsonArray(JsonValue.Create(typeName)!, JsonValue.Create("null")!),
                };
            }
        }

        if (schemas.Count == 1)
        {
            return schemas[0];
        }

        return new JsonObject { ["anyOf"] = new JsonArray(schemas.ToArray()) };
    }

    static JsonNode ObjectToJsonSchema(ObjectType type)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var property in type.Properties)
        {
            properties[property.Name] = WithDescription(
                ToJsonSchema(property.Type),
                property.Description
            );
            if (!property.Optional)
            {
                required.Add(property.Name);
            }
        }

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["additionalProperties"] =
                type.IndexSignature is null
                    ? JsonValue.Create(false)!
                    : ToJsonSchema(type.IndexSignature),
        };
        if (required.Count > 0)
        {
            schema["required"] = required;
        }

        return schema;
    }

    static bool IsNullConstSchema(JsonNode schema) =>
        schema is JsonObject obj
        && obj.TryGetPropertyValue("const", out var constNode)
        && (
            constNode is null
            || (
                constNode is JsonValue jsonValue
                && jsonValue.GetValueKind() == System.Text.Json.JsonValueKind.Null
            )
        );

    static JsonNode? ToJsonValue(object value) =>
        value switch
        {
            string s => JsonValue.Create(s),
            bool b => JsonValue.Create(b),
            byte
            or sbyte
            or short
            or ushort
            or int
            or uint
            or long
            or ulong
            or float
            or double
            or decimal => JsonValue.Create(Convert.ToDouble(value)),
            _ => throw new TypeSchemaException("Literal value must be a string, number, or boolean."),
        };

    public static TypeNode FromJsonSchema(JsonNode schema)
    {
        var description = ReadDescription(schema);
        return WithDocumentation(description, FromJsonSchemaStructural(StripDescription(schema)));
    }

    static TypeNode WithDocumentation(string? description, TypeNode type)
    {
        if (description is null || type is DocumentedType)
        {
            return type;
        }

        return new DocumentedType(description, type);
    }

    static string? ReadDescription(JsonNode schema)
    {
        if (
            schema is JsonObject obj
            && obj.TryGetPropertyValue("description", out var descriptionNode)
            && descriptionNode is JsonValue value
            && value.TryGetValue<string>(out var description)
        )
        {
            var trimmed = description.Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }

        return null;
    }

    static JsonNode StripDescription(JsonNode schema)
    {
        if (schema is not JsonObject obj || !obj.ContainsKey("description"))
        {
            return schema;
        }

        var clone = obj.DeepClone()!.AsObject();
        clone.Remove("description");
        if (clone.Count == 0)
        {
            return JsonValue.Create(true)!;
        }

        return clone;
    }

    static TypeNode FromJsonSchemaStructural(JsonNode schema)
    {
        if (schema is JsonValue value)
        {
            if (value.TryGetValue<bool>(out var flag))
            {
                return flag ? new UnknownType() : new NeverType();
            }

            throw new TypeSchemaException("JSON Schema must be a boolean or object");
        }

        if (schema is not JsonObject obj)
        {
            throw new TypeSchemaException("JSON Schema must be a boolean or object");
        }

        var keys = obj.Where(pair => !AnnotationKeywords.Contains(pair.Key))
            .Select(pair => pair.Key)
            .ToList();
        if (keys.Count == 0)
        {
            return new UnknownType();
        }

        AssertSupported(obj);

        if (obj.TryGetPropertyValue("const", out var constNode))
        {
            return ConstToType(constNode);
        }

        if (obj.TryGetPropertyValue("enum", out var enumNode))
        {
            if (enumNode is not JsonArray enumValues || enumValues.Count == 0)
            {
                throw new TypeSchemaException("'enum' must be a non-empty array");
            }

            return new UnionType(enumValues.Select(ConstToType).ToList());
        }

        if (obj.TryGetPropertyValue("anyOf", out var anyOf))
        {
            return new UnionType(RequireSchemaArray(anyOf, "anyOf").Select(FromJsonSchema).ToList());
        }

        if (obj.TryGetPropertyValue("oneOf", out var oneOf))
        {
            return new UnionType(RequireSchemaArray(oneOf, "oneOf").Select(FromJsonSchema).ToList());
        }

        if (obj.TryGetPropertyValue("allOf", out var allOf))
        {
            var parts = RequireSchemaArray(allOf, "allOf");
            if (parts.Count == 1)
            {
                return FromJsonSchema(parts[0]);
            }

            throw new TypeSchemaException(
                "'allOf' with multiple branches cannot be expressed as a TypeScript type in this dialect"
            );
        }

        obj.TryGetPropertyValue("type", out var typeNode);
        if (IsArrayType(typeNode))
        {
            if (obj.TryGetPropertyValue("prefixItems", out var prefixItems))
            {
                return new TupleType(
                    RequireSchemaArray(prefixItems, "prefixItems").Select(FromJsonSchema).ToList()
                );
            }

            if (!obj.TryGetPropertyValue("items", out var items) || items is null)
            {
                return new ArrayType(new UnknownType());
            }

            return new ArrayType(FromJsonSchema(items));
        }

        if (
            IsObjectTypeKeyword(typeNode)
            || (
                typeNode is null
                && (obj.ContainsKey("properties") || obj.ContainsKey("additionalProperties"))
            )
        )
        {
            return ObjectFromSchema(obj);
        }

        if (typeNode is not null)
        {
            var baseType = TypeFromTypeKeyword(typeNode);
            var remaining = keys.Where(key => key != "type").ToList();
            if (remaining.Count == 0)
            {
                return baseType;
            }

            if (
                obj.ContainsKey("properties")
                || obj.ContainsKey("additionalProperties")
                || obj.ContainsKey("required")
            )
            {
                return ObjectFromSchema(obj);
            }

            throw new TypeSchemaException("Unsupported combination of JSON Schema keywords");
        }

        throw new TypeSchemaException("Unable to convert JSON Schema to a TypeScript type");
    }

    static TypeNode ObjectFromSchema(JsonObject schema)
    {
        var hasProperties = schema.TryGetPropertyValue("properties", out var propertiesNode);
        JsonObject propertiesObj;
        if (!hasProperties)
        {
            propertiesObj = new JsonObject();
        }
        else if (propertiesNode is JsonObject props)
        {
            propertiesObj = props;
        }
        else
        {
            throw new TypeSchemaException("'properties' must be an object");
        }

        var required = new HashSet<string>(StringComparer.Ordinal);
        if (schema.TryGetPropertyValue("required", out var requiredNode) && requiredNode is not null)
        {
            if (requiredNode is not JsonArray requiredArray)
            {
                throw new TypeSchemaException("'required' must be an array of strings");
            }

            foreach (var item in requiredArray)
            {
                if (item is not JsonValue rv || !rv.TryGetValue<string>(out var name))
                {
                    throw new TypeSchemaException("'required' must be an array of strings");
                }

                required.Add(name);
            }
        }

        TypeNode? indexSignature = null;
        var hasAdditional = schema.TryGetPropertyValue("additionalProperties", out var additional);
        if (!hasAdditional || additional is null)
        {
            indexSignature = null;
        }
        else if (additional is JsonValue av && av.TryGetValue<bool>(out var flag))
        {
            indexSignature = flag ? new UnknownType() : null;
        }
        else
        {
            indexSignature = FromJsonSchema(additional);
        }

        var propertyNames = propertiesObj.Select(pair => pair.Key).ToList();
        if (propertyNames.Count == 0 && !hasProperties)
        {
            if (!hasAdditional)
            {
                return new ObjectKeywordType();
            }

            if (indexSignature is not null)
            {
                return new RecordType(indexSignature);
            }

            return new ObjectType([]);
        }

        if (propertyNames.Count == 0 && indexSignature is not null)
        {
            return new RecordType(indexSignature);
        }

        var properties = propertyNames
            .Select(name =>
            {
                var propertySchema = propertiesObj[name]!;
                var description = ReadDescription(propertySchema);
                return new ObjectProperty(
                    name,
                    Optional: !required.Contains(name),
                    Type: FromJsonSchemaStructural(StripDescription(propertySchema)),
                    Description: description
                );
            })
            .ToList();

        var additionalIsFalse =
            additional is JsonValue falseAdditional
            && falseAdditional.TryGetValue<bool>(out var additionalFlag)
            && additionalFlag == false;
        var includeIndex = indexSignature is not null && !additionalIsFalse;

        if ((!hasAdditional || additionalIsFalse) && IsRepositoryObjectShape(properties, required))
        {
            return new RepositoryType();
        }

        return new ObjectType(properties, includeIndex ? indexSignature : null);
    }

    static readonly string[] RepositoryPropertyNames = ["defaultBranch", "id", "name", "url"];

    static bool IsRepositoryObjectShape(
        IReadOnlyList<ObjectProperty> properties,
        HashSet<string> required
    )
    {
        if (properties.Count != RepositoryPropertyNames.Length)
        {
            return false;
        }

        var byName = properties.ToDictionary(property => property.Name, StringComparer.Ordinal);
        foreach (var name in RepositoryPropertyNames)
        {
            if (
                !byName.TryGetValue(name, out var property)
                || property.Optional
                || !required.Contains(name)
                || property.Type is not PrimitiveType { Name: "string" }
            )
            {
                return false;
            }
        }

        return true;
    }

    static bool IsArrayType(JsonNode? typeNode)
    {
        if (typeNode is JsonValue value && value.TryGetValue<string>(out var name))
        {
            return name == "array";
        }

        if (typeNode is JsonArray array && array.Count == 1)
        {
            return array[0] is JsonValue only
                && only.TryGetValue<string>(out var onlyName)
                && onlyName == "array";
        }

        return false;
    }

    static bool IsObjectTypeKeyword(JsonNode? typeNode) =>
        typeNode is JsonValue value
        && value.TryGetValue<string>(out var name)
        && name == "object";

    static TypeNode TypeFromTypeKeyword(JsonNode typeNode)
    {
        if (typeNode is JsonValue value && value.TryGetValue<string>(out var name))
        {
            return name switch
            {
                "string" or "number" or "boolean" => new PrimitiveType(name),
                "integer" => new PrimitiveType("number"),
                "object" => new ObjectKeywordType(),
                "array" => new ArrayType(new UnknownType()),
                "null" => new NullType(),
                _ => throw new TypeSchemaException($"Unsupported JSON Schema type '{name}'"),
            };
        }

        if (typeNode is JsonArray array)
        {
            if (array.Count == 0)
            {
                throw new TypeSchemaException("'type' array must not be empty");
            }

            return new UnionType(
                array
                    .Select(item =>
                        item is null
                            ? throw new TypeSchemaException("'type' array entries must not be null")
                            : TypeFromTypeKeyword(item)
                    )
                    .ToList()
            );
        }

        throw new TypeSchemaException("'type' must be a string or array of strings");
    }

    static TypeNode ConstToType(JsonNode? node)
    {
        if (node is null)
        {
            return new NullType();
        }

        if (node is JsonValue value)
        {
            if (value.TryGetValue<string>(out var s))
            {
                return new LiteralType(s);
            }

            if (value.TryGetValue<bool>(out var b))
            {
                return new LiteralType(b);
            }

            if (value.TryGetValue<double>(out var d))
            {
                return new LiteralType(d);
            }
        }

        throw new TypeSchemaException("'const' value must be a primitive or null");
    }

    static IReadOnlyList<JsonNode> RequireSchemaArray(JsonNode? node, string keyword)
    {
        if (node is not JsonArray array || array.Count == 0)
        {
            throw new TypeSchemaException($"'{keyword}' must be a non-empty array");
        }

        return array.Where(item => item is not null).Cast<JsonNode>().ToList();
    }

    static readonly HashSet<string> AnnotationKeywords =
    [
        "title",
        "description",
        "default",
        "examples",
        "$comment",
        "$id",
        "$schema",
        "$anchor",
        "$defs",
        "definitions",
        "readOnly",
        "writeOnly",
        "deprecated",
    ];

    static readonly HashSet<string> SupportedKeywords =
    [
        "type",
        "properties",
        "required",
        "additionalProperties",
        "items",
        "prefixItems",
        "enum",
        "const",
        "allOf",
        "anyOf",
        "oneOf",
        ..AnnotationKeywords,
    ];

    static void AssertSupported(JsonObject schema)
    {
        foreach (var key in schema.Select(pair => pair.Key))
        {
            if (!SupportedKeywords.Contains(key))
            {
                throw new TypeSchemaException($"Unsupported JSON Schema keyword '{key}'");
            }
        }
    }
}
