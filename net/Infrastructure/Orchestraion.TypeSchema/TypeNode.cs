namespace Orchestraion.TypeSchema;

abstract record TypeNode;

sealed record UnknownType : TypeNode;

sealed record NeverType : TypeNode;

sealed record NullType : TypeNode;

sealed record PrimitiveType(string Name) : TypeNode;

sealed record ObjectKeywordType : TypeNode;

sealed record LiteralType(object Value) : TypeNode;

sealed record UnionType(IReadOnlyList<TypeNode> Members) : TypeNode;

sealed record ArrayType(TypeNode Element) : TypeNode;

sealed record TupleType(IReadOnlyList<TypeNode> Elements) : TypeNode;

sealed record RecordType(TypeNode Value) : TypeNode;

sealed record ObjectProperty(string Name, bool Optional, TypeNode Type, string? Description = null);

sealed record ObjectType(
    IReadOnlyList<ObjectProperty> Properties,
    TypeNode? IndexSignature = null
) : TypeNode;

/// <summary>
/// Registered Projects repository. Runtime JSON is
/// <c>{ id, name, url, defaultBranch }</c>; form/storage is a UUID string.
/// </summary>
sealed record RepositoryType : TypeNode;

/// <summary>JSDoc description attached to a type expression.</summary>
sealed record DocumentedType(string Description, TypeNode Type) : TypeNode;
