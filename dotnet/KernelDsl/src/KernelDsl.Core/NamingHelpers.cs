using System.Text;

#if KERNEL_DSL_EMBEDDED
namespace Everapp.KernelDsl.Embedded;
#else
namespace Everapp.KernelDsl;
#endif

public sealed record GeneratedArtifact(string FileName, string Content);

public enum TestFrameworkKind
{
    XUnit,
    NUnit
}

public sealed record EmitOptions(string? RootNamespace = null);

internal static class NamingHelpers
{
    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
        "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw",
        "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using",
        "virtual", "void", "volatile", "while"
    };

    public static string ToPascalCase(string identifier)
    {
        if (string.IsNullOrEmpty(identifier))
        {
            return identifier;
        }

        var sb = new StringBuilder(identifier.Length);
        bool upperNext = true;
        foreach (char c in identifier)
        {
            if (c == '_' || c == '-' || c == ' ' || c == '.')
            {
                upperNext = true;
                continue;
            }
            sb.Append(upperNext ? char.ToUpperInvariant(c) : c);
            upperNext = false;
        }
        return sb.Length > 0 ? EscapeIfKeyword(sb.ToString()) : identifier;
    }

    public static string ToCamelCase(string identifier)
    {
        string pascal = ToPascalCase(identifier);
        if (pascal.StartsWith("@", StringComparison.Ordinal))
        {
            pascal = pascal.Substring(1);
        }
        if (string.IsNullOrEmpty(pascal))
        {
            return pascal;
        }
        string camel = char.ToLowerInvariant(pascal[0]) + pascal.Substring(1);
        return EscapeIfKeyword(camel);
    }

    public static string EscapeIfKeyword(string identifier) =>
        CSharpKeywords.Contains(identifier) ? "@" + identifier : identifier;

    public static bool IsSingleIdentifier(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        string s = text!.Trim();
        if (!((s[0] >= 'A' && s[0] <= 'Z') || (s[0] >= 'a' && s[0] <= 'z') || s[0] == '_'))
        {
            return false;
        }
        for (int i = 1; i < s.Length; i++)
        {
            char c = s[i];
            if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
            {
                return false;
            }
        }
        return true;
    }

    public static string ResolveStateEnumName(ModelDecl model)
    {
        if (model.States?.StateFieldName is not null)
        {
            FieldDecl? field = model.Fields.FirstOrDefault(f => f.Name == model.States.StateFieldName);
            if (field is not null)
            {
                string t = field.TypeText.Trim();
                if (t.EndsWith("?", StringComparison.Ordinal))
                {
                    t = t.Substring(0, t.Length - 1).Trim();
                }
                else if (t.StartsWith("Optional<", StringComparison.Ordinal) && t.EndsWith(">", StringComparison.Ordinal))
                {
                    t = t.Substring("Optional<".Length, t.Length - "Optional<".Length - 1).Trim();
                }
                if (IsSingleIdentifier(t))
                {
                    return ToPascalCase(t);
                }
            }
        }
        return $"{ToPascalCase(model.Name)}State";
    }

    public static string ResolveStatePropertyName(ModelDecl model) =>
        model.States?.StateFieldName is not null
            ? ToPascalCase(model.States.StateFieldName)
            : "State";

    public static string ResolveDomainNamespace(DomainDecl domain, EmitOptions? options)
    {
        string domainNs = ToPascalCase(domain.Name);
        if (options?.RootNamespace is not null && !string.IsNullOrWhiteSpace(options.RootNamespace))
        {
            return $"{options.RootNamespace.Trim()}.{domainNs}";
        }
        return $"Everapp.Generated.{domainNs}";
    }

    public static string EscapeStringLiteral(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (char c in value)
        {
            sb.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ => c.ToString()
            });
        }
        sb.Append('"');
        return sb.ToString();
    }
}
