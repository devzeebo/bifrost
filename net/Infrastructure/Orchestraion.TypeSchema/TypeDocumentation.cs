namespace Orchestraion.TypeSchema;

public static class TypeDocumentation
{
    public static bool IsFullyDocumented(string? typescript)
    {
        try
        {
            return IsFullyDocumented(TypeParser.Parse(typescript));
        }
        catch (TypeSchemaException)
        {
            return false;
        }
    }

    internal static bool IsFullyDocumented(TypeNode type)
    {
        var root = Unwrap(type);
        if (root is ObjectType objectType)
        {
            return objectType.Properties.All(property =>
                !string.IsNullOrWhiteSpace(property.Description)
            );
        }

        return type is DocumentedType documented
            && !string.IsNullOrWhiteSpace(documented.Description);
    }

    internal static string? TypeDescription(TypeNode type) =>
        type is DocumentedType documented ? documented.Description : null;

    static TypeNode Unwrap(TypeNode type) =>
        type is DocumentedType documented ? documented.Type : type;
}
