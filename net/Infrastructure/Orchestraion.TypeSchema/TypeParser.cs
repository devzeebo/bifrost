using System.Globalization;

namespace Orchestraion.TypeSchema;

static class TypeParser
{
    public static TypeNode Parse(string? input)
    {
        if (input is null)
        {
            throw new TypeSchemaException("Type expression is empty");
        }

        var trimmed = input.Trim();
        if (trimmed.Length == 0)
        {
            throw new TypeSchemaException("Type expression is empty");
        }

        return new Parser(trimmed).ParseTopLevel();
    }

    abstract record Token;

    sealed record IdentToken(string Value) : Token;

    sealed record StringToken(string Value) : Token;

    sealed record NumberToken(double Value) : Token;

    sealed record PunctToken(char Value) : Token;

    sealed record JsDocToken(string Value) : Token;

    sealed record EofToken : Token;

    static string NormalizeJsDoc(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            throw new TypeSchemaException("JSDoc comment must not be empty");
        }

        if (trimmed.Contains("*/", StringComparison.Ordinal))
        {
            throw new TypeSchemaException("JSDoc description must not contain */");
        }

        return trimmed;
    }

    static string StripLeadingJsDocStar(string line)
    {
        var i = 0;
        while (i < line.Length && char.IsWhiteSpace(line[i]))
        {
            i += 1;
        }

        if (i < line.Length && line[i] == '*')
        {
            i += 1;
            if (i < line.Length && line[i] == ' ')
            {
                i += 1;
            }
        }

        return line[i..].TrimEnd();
    }

    static List<Token> Tokenize(string input)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < input.Length)
        {
            var ch = input[i];
            if (char.IsWhiteSpace(ch))
            {
                i += 1;
                continue;
            }

            if (ch == '/' && i + 1 < input.Length && input[i + 1] == '/')
            {
                i += 2;
                while (i < input.Length && input[i] != '\n')
                {
                    i += 1;
                }

                continue;
            }

            if (ch == '/' && i + 1 < input.Length && input[i + 1] == '*')
            {
                var isJsDoc = i + 2 < input.Length && input[i + 2] == '*';
                i += isJsDoc ? 3 : 2;
                var body = new System.Text.StringBuilder();
                while (i + 1 < input.Length && !(input[i] == '*' && input[i + 1] == '/'))
                {
                    body.Append(input[i]);
                    i += 1;
                }

                if (i + 1 >= input.Length)
                {
                    throw new TypeSchemaException("Unterminated block comment in type");
                }

                i += 2;
                if (isJsDoc)
                {
                    var lines = body.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
                    for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                    {
                        lines[lineIndex] = StripLeadingJsDocStar(lines[lineIndex]);
                    }

                    var cleaned = string.Join('\n', lines).Trim('\n');
                    tokens.Add(new JsDocToken(NormalizeJsDoc(cleaned)));
                }

                continue;
            }

            if (ch is '"' or '\'')
            {
                var quote = ch;
                i += 1;
                var value = new System.Text.StringBuilder();
                while (i < input.Length && input[i] != quote)
                {
                    if (input[i] == '\\' && i + 1 < input.Length)
                    {
                        value.Append(input[i + 1]);
                        i += 2;
                        continue;
                    }

                    value.Append(input[i]);
                    i += 1;
                }

                if (i >= input.Length)
                {
                    throw new TypeSchemaException("Unterminated string literal in type");
                }

                i += 1;
                tokens.Add(new StringToken(value.ToString()));
                continue;
            }

            if (
                char.IsAsciiDigit(ch)
                || (ch == '-' && i + 1 < input.Length && char.IsAsciiDigit(input[i + 1]))
            )
            {
                var start = i;
                i += 1;
                while (i < input.Length && (char.IsAsciiDigit(input[i]) || input[i] == '.'))
                {
                    i += 1;
                }

                var raw = input[start..i];
                if (
                    !double.TryParse(
                        raw,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out var number
                    )
                )
                {
                    throw new TypeSchemaException($"Invalid number literal '{raw}'");
                }

                tokens.Add(new NumberToken(number));
                continue;
            }

            if ("{}[]():;,|?<>&".Contains(ch))
            {
                tokens.Add(new PunctToken(ch));
                i += 1;
                continue;
            }

            if (char.IsAsciiLetter(ch) || ch is '_' or '$')
            {
                var start = i;
                i += 1;
                while (
                    i < input.Length
                    && (char.IsAsciiLetterOrDigit(input[i]) || input[i] is '_' or '$')
                )
                {
                    i += 1;
                }

                tokens.Add(new IdentToken(input[start..i]));
                continue;
            }

            throw new TypeSchemaException($"Unexpected character '{ch}' in type");
        }

        tokens.Add(new EofToken());
        return tokens;
    }

    sealed class Parser(string input)
    {
        readonly List<Token> tokens = Tokenize(input);
        int index;

        public TypeNode ParseTopLevel()
        {
            var type = ParseDocumentedUnion();
            if (Peek() is not EofToken)
            {
                throw new TypeSchemaException("Unexpected tokens after type expression");
            }

            return type;
        }

        Token Peek() => index < tokens.Count ? tokens[index] : new EofToken();

        Token PeekAt(int offset) =>
            index + offset < tokens.Count ? tokens[index + offset] : new EofToken();

        Token Advance()
        {
            var token = Peek();
            if (token is not EofToken)
            {
                index += 1;
            }

            return token;
        }

        void ExpectPunct(char value)
        {
            if (Advance() is not PunctToken punct || punct.Value != value)
            {
                throw new TypeSchemaException($"Expected '{value}'");
            }
        }

        bool IsPunct(Token token, char value) => token is PunctToken punct && punct.Value == value;

        string? TakeJsDoc()
        {
            if (Peek() is not JsDocToken jsDoc)
            {
                return null;
            }

            Advance();
            return jsDoc.Value;
        }

        static TypeNode WithDocumentation(string? description, TypeNode type)
        {
            if (description is null)
            {
                return type;
            }

            if (type is DocumentedType)
            {
                throw new TypeSchemaException("Nested JSDoc descriptions are not allowed");
            }

            return new DocumentedType(description, type);
        }

        TypeNode ParseDocumentedUnion() => WithDocumentation(TakeJsDoc(), ParseUnion());

        TypeNode ParseUnion()
        {
            var members = new List<TypeNode> { ParseArrayPostfix() };
            while (IsPunct(Peek(), '|'))
            {
                Advance();
                members.Add(ParseArrayPostfix());
            }

            return members.Count == 1 ? members[0] : new UnionType(FlattenUnion(members));
        }

        TypeNode ParseArrayPostfix()
        {
            var type = ParsePrimary();
            while (IsPunct(Peek(), '[') && IsPunct(PeekAt(1), ']'))
            {
                Advance();
                Advance();
                type = new ArrayType(type);
            }

            return type;
        }

        TypeNode ParsePrimary()
        {
            var token = Peek();
            if (token is IdentToken ident)
            {
                Advance();
                return ident.Value switch
                {
                    "unknown" or "any" => new UnknownType(),
                    "never" => new NeverType(),
                    "string" or "number" or "boolean" => new PrimitiveType(ident.Value),
                    "object" => new ObjectKeywordType(),
                    "true" => new LiteralType(true),
                    "false" => new LiteralType(false),
                    "null" => new NullType(),
                    "Array" => ParseArrayGeneric(),
                    "Record" => ParseRecordGeneric(),
                    "Repository" => new RepositoryType(),
                    _ => throw new TypeSchemaException($"Unsupported type name '{ident.Value}'"),
                };
            }

            if (token is StringToken str)
            {
                Advance();
                return new LiteralType(str.Value);
            }

            if (token is NumberToken num)
            {
                Advance();
                return new LiteralType(num.Value);
            }

            if (IsPunct(token, '{'))
            {
                return ParseObject();
            }

            if (IsPunct(token, '['))
            {
                return ParseTuple();
            }

            if (IsPunct(token, '('))
            {
                Advance();
                var inner = ParseDocumentedUnion();
                ExpectPunct(')');
                return inner;
            }

            throw new TypeSchemaException("Expected a type expression");
        }

        TypeNode ParseArrayGeneric()
        {
            ExpectPunct('<');
            var element = ParseDocumentedUnion();
            ExpectPunct('>');
            return new ArrayType(element);
        }

        TypeNode ParseRecordGeneric()
        {
            ExpectPunct('<');
            var key = ParseUnion();
            if (key is not PrimitiveType { Name: "string" })
            {
                throw new TypeSchemaException("Record key type must be 'string'");
            }

            ExpectPunct(',');
            var value = ParseDocumentedUnion();
            ExpectPunct('>');
            return new RecordType(value);
        }

        TypeNode ParseObject()
        {
            ExpectPunct('{');
            var properties = new List<ObjectProperty>();
            TypeNode? indexSignature = null;

            while (!IsPunct(Peek(), '}'))
            {
                if (IsPunct(Peek(), '['))
                {
                    Advance();
                    if (Advance() is not IdentToken)
                    {
                        throw new TypeSchemaException("Expected index signature parameter name");
                    }

                    ExpectPunct(':');
                    if (Advance() is not IdentToken keyType || keyType.Value != "string")
                    {
                        throw new TypeSchemaException("Index signature key type must be 'string'");
                    }

                    ExpectPunct(']');
                    ExpectPunct(':');
                    if (indexSignature is not null)
                    {
                        throw new TypeSchemaException("Only one index signature is allowed");
                    }

                    indexSignature = ParseDocumentedUnion();
                }
                else
                {
                    var description = TakeJsDoc();
                    var nameToken = Advance();
                    var name = nameToken switch
                    {
                        IdentToken id => id.Value,
                        StringToken s => s.Value,
                        _ => throw new TypeSchemaException("Expected property name"),
                    };
                    var optional = false;
                    if (IsPunct(Peek(), '?'))
                    {
                        Advance();
                        optional = true;
                    }

                    ExpectPunct(':');
                    properties.Add(
                        new ObjectProperty(name, optional, ParseDocumentedUnion(), description)
                    );
                }

                if (IsPunct(Peek(), ';') || IsPunct(Peek(), ','))
                {
                    Advance();
                }
            }

            ExpectPunct('}');

            if (properties.Count == 0 && indexSignature is not null)
            {
                return new RecordType(indexSignature);
            }

            return new ObjectType(properties, indexSignature);
        }

        TypeNode ParseTuple()
        {
            ExpectPunct('[');
            var elements = new List<TypeNode>();
            if (!IsPunct(Peek(), ']'))
            {
                elements.Add(ParseDocumentedUnion());
                while (IsPunct(Peek(), ','))
                {
                    Advance();
                    if (IsPunct(Peek(), ']'))
                    {
                        break;
                    }

                    elements.Add(ParseDocumentedUnion());
                }
            }

            ExpectPunct(']');
            return new TupleType(elements);
        }
    }

    static IReadOnlyList<TypeNode> FlattenUnion(IReadOnlyList<TypeNode> members)
    {
        var result = new List<TypeNode>();
        foreach (var member in members)
        {
            if (member is UnionType union)
            {
                result.AddRange(union.Members);
            }
            else
            {
                result.Add(member);
            }
        }

        return result;
    }
}
