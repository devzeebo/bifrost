namespace Orchestraion.TypeSchema;

/// <summary>
/// Whether a type can be expressed as an OpenAI-style strict JSON Schema
/// (closed objects, no unknown / open records).
/// </summary>
public static class TypeSchemaStrictness
{
    public static bool IsStrictCompatible(string? typescript)
    {
        try
        {
            return IsStrictCompatible(TypeParser.Parse(typescript));
        }
        catch (TypeSchemaException)
        {
            return false;
        }
    }

    internal static bool IsStrictCompatible(TypeNode type) =>
        type switch
        {
            DocumentedType documented => IsStrictCompatible(documented.Type),
            UnknownType => false,
            NeverType => false,
            ObjectKeywordType => false,
            RecordType => false,
            NullType => true,
            PrimitiveType => true,
            LiteralType => true,
            RepositoryType => true,
            ArrayType array => IsStrictCompatible(array.Element),
            TupleType tuple => tuple.Elements.All(IsStrictCompatible),
            UnionType union => union.Members.All(IsStrictCompatible),
            ObjectType objectType => objectType.IndexSignature is null
                && objectType.Properties.All(property => IsStrictCompatible(property.Type)),
            _ => false,
        };
}
