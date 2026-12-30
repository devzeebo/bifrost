using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Orchestraion.TypeSchema;

enum FormatStyle
{
    Minify,
    Pretty,
}

static class TypeFormatter
{
    public static string Minify(TypeNode type) => Format(type, FormatStyle.Minify, indent: 0);

    public static string Pretty(TypeNode type) => Format(type, FormatStyle.Pretty, indent: 0);

    /// <summary>Canonical storage form (minified).</summary>
    public static string Format(TypeNode type) => Minify(type);

    static string Format(TypeNode type, FormatStyle style, int indent) =>
        type switch
        {
            UnknownType => "unknown",
            NeverType => "never",
            NullType => "null",
            PrimitiveType p => p.Name,
            ObjectKeywordType => "object",
            LiteralType lit => FormatLiteral(lit.Value),
            UnionType u => FormatUnion(u.Members, style, indent),
            ArrayType a => FormatArray(a.Element, style, indent),
            TupleType t => FormatTuple(t.Elements, style, indent),
            RecordType r => FormatRecord(r.Value, style, indent),
            RepositoryType => "Repository",
            DocumentedType d => FormatDocumented(d.Description, d.Type, style, indent),
            ObjectType o => style == FormatStyle.Minify
                ? FormatObjectMinify(o)
                : FormatObjectPretty(o, indent),
            _ => throw new TypeSchemaException($"Unsupported type node '{type.GetType().Name}'."),
        };

    static bool NeedsParensForArray(TypeNode type) => type is UnionType or DocumentedType;

    static string FormatJsDocMinify(string description) => $"/** {description} */";

    static string FormatJsDocPretty(string description, int indent)
    {
        var pad = new string(' ', indent);
        if (!description.Contains('\n'))
        {
            return $"{pad}/** {description} */";
        }

        var lines = description.Split('\n');
        var body = string.Join('\n', lines.Select(line => $"{pad} * {line}"));
        return $"{pad}/**\n{body}\n{pad} */";
    }

    static string FormatDocumented(
        string description,
        TypeNode type,
        FormatStyle style,
        int indent
    )
    {
        var inner = Format(type, style, indent);
        if (style == FormatStyle.Minify)
        {
            return FormatJsDocMinify(description) + inner;
        }

        if (!description.Contains('\n') && !IsMultiline(inner))
        {
            return $"{FormatJsDocMinify(description)} {inner}";
        }

        return $"{FormatJsDocPretty(description, indent)}\n{IndentBlock(inner, indent)}";
    }

    static bool IsMultiline(string formatted) => formatted.Contains('\n');

    static string IndentBlock(string formatted, int indent)
    {
        var pad = new string(' ', indent);
        var lines = formatted.Split('\n');
        return string.Join(
            "\n",
            lines.Select(line => line.Length == 0 ? line : pad + line)
        );
    }

    static string FormatUnion(IReadOnlyList<TypeNode> members, FormatStyle style, int indent)
    {
        var formatted = members.Select(member => Format(member, style, indent)).ToList();
        if (style == FormatStyle.Minify)
        {
            return string.Join("|", formatted);
        }

        if (formatted.Any(IsMultiline))
        {
            return string.Join("\n| ", formatted);
        }

        return string.Join(" | ", formatted);
    }

    static string FormatArray(TypeNode element, FormatStyle style, int indent)
    {
        var inner = Format(element, style, indent);
        var wrapped =
            NeedsParensForArray(element) || IsMultiline(inner) ? $"({inner})" : inner;
        return $"{wrapped}[]";
    }

    static string FormatTuple(IReadOnlyList<TypeNode> elements, FormatStyle style, int indent)
    {
        var parts = elements.Select(element => Format(element, style, indent)).ToList();
        if (style == FormatStyle.Minify)
        {
            return "[" + string.Join(",", parts) + "]";
        }

        if (parts.Any(IsMultiline))
        {
            var pad = new string(' ', indent + 2);
            var closing = new string(' ', indent);
            var body = string.Join(",\n", parts.Select(part => pad + part));
            return $"[\n{body}\n{closing}]";
        }

        return "[" + string.Join(", ", parts) + "]";
    }

    static string FormatRecord(TypeNode value, FormatStyle style, int indent)
    {
        var inner = Format(value, style, indent);
        if (style == FormatStyle.Minify)
        {
            return $"Record<string,{inner}>";
        }

        if (IsMultiline(inner))
        {
            return $"Record<\n  string,\n{IndentBlock(inner, indent + 2)}\n>";
        }

        return $"Record<string, {inner}>";
    }

    static string FormatObjectMinify(ObjectType type)
    {
        var parts = type.Properties.Select(FormatPropertyMinify).ToList();
        if (type.IndexSignature is not null)
        {
            parts.Add($"[key:string]:{Format(type.IndexSignature, FormatStyle.Minify, 0)}");
        }

        if (parts.Count == 0)
        {
            return "{}";
        }

        return "{" + string.Join(";", parts) + "}";
    }

    static string FormatObjectPretty(ObjectType type, int indent)
    {
        var parts = type.Properties.Select(p => FormatPropertyPretty(p, indent + 2)).ToList();
        if (type.IndexSignature is not null)
        {
            parts.Add(
                $"[key: string]: {Format(type.IndexSignature, FormatStyle.Pretty, indent + 2)}"
            );
        }

        if (parts.Count == 0)
        {
            return "{}";
        }

        var pad = new string(' ', indent + 2);
        var closing = new string(' ', indent);
        var body = new StringBuilder();
        for (var i = 0; i < parts.Count; i++)
        {
            if (i > 0)
            {
                body.Append('\n');
            }

            var partLines = parts[i].Split('\n');
            for (var lineIndex = 0; lineIndex < partLines.Length; lineIndex++)
            {
                if (lineIndex > 0)
                {
                    body.Append('\n');
                }

                body.Append(pad);
                body.Append(partLines[lineIndex]);
            }

            body.Append(';');
        }

        return "{\n" + body + "\n" + closing + "}";
    }

    static string FormatPropertyMinify(ObjectProperty property)
    {
        var docs =
            property.Description is null ? "" : FormatJsDocMinify(property.Description);
        return $"{docs}{FormatPropertyName(property.Name)}{(property.Optional ? "?" : "")}:{Format(property.Type, FormatStyle.Minify, 0)}";
    }

    static string FormatPropertyPretty(ObjectProperty property, int indent)
    {
        var typeText = Format(property.Type, FormatStyle.Pretty, indent);
        var nameLine =
            $"{FormatPropertyName(property.Name)}{(property.Optional ? "?" : "")}: {typeText}";
        if (property.Description is null)
        {
            return nameLine;
        }

        return $"{FormatJsDocPretty(property.Description, 0)}\n{nameLine}";
    }

    static string FormatPropertyName(string name) =>
        IsIdentifier(name) ? name : JsonSerializer.Serialize(name);

    static bool IsIdentifier(string name)
    {
        if (name.Length == 0)
        {
            return false;
        }

        if (!(char.IsAsciiLetter(name[0]) || name[0] is '_' or '$'))
        {
            return false;
        }

        for (var i = 1; i < name.Length; i++)
        {
            if (!(char.IsAsciiLetterOrDigit(name[i]) || name[i] is '_' or '$'))
            {
                return false;
            }
        }

        return true;
    }

    static string FormatLiteral(object value) =>
        value switch
        {
            string s => JsonSerializer.Serialize(s),
            bool b => b ? "true" : "false",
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
            or decimal => Convert.ToString(value, CultureInfo.InvariantCulture)!,
            _ => throw new TypeSchemaException("Literal value must be a string, number, or boolean."),
        };
}
