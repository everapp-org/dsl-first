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

/// <summary>
/// Shared, collision-free C# identifier mapping for a <see cref="KernelDocument"/>,
/// consumed identically by <see cref="CSharpCodeEmitter"/> and <see cref="TestSuiteEmitter"/>.
/// </summary>
internal sealed class DocumentNameMap
{
    private readonly Dictionary<DomainDecl, DomainNameMap> _domains;

    private DocumentNameMap(Dictionary<DomainDecl, DomainNameMap> domains) => _domains = domains;

    public DomainNameMap ForDomain(DomainDecl domain) => _domains[domain];

    public static DocumentNameMap Build(KernelDocument document, EmitOptions? options)
    {
        var domainIds = NamingHelpers.BuildUniqueIdentifierMap(document.Domains.Select(d => d.Name));
        var map = new Dictionary<DomainDecl, DomainNameMap>();
        foreach (DomainDecl domain in document.Domains)
        {
            string domainCs = domainIds[domain.Name];
            string domainNs = options?.RootNamespace is not null && !string.IsNullOrWhiteSpace(options.RootNamespace)
                ? $"{options.RootNamespace.Trim()}.{NamingHelpers.StripLeadingAt(domainCs)}"
                : $"Everapp.Generated.{NamingHelpers.StripLeadingAt(domainCs)}";
            map[domain] = DomainNameMap.Build(domain, domainCs, domainNs);
        }
        return new DocumentNameMap(map);
    }
}

internal sealed class DomainNameMap
{
    public string DomainName { get; }
    public string Namespace { get; }
    private readonly Dictionary<ModelDecl, ModelNameMap> _models;
    private readonly Dictionary<ServiceDecl, ServiceNameMap> _services;
    public Dictionary<string, string> EventNames { get; }

    private DomainNameMap(
        string domainName,
        string ns,
        Dictionary<ModelDecl, ModelNameMap> models,
        Dictionary<ServiceDecl, ServiceNameMap> services,
        Dictionary<string, string> eventNames)
    {
        DomainName = domainName;
        Namespace = ns;
        _models = models;
        _services = services;
        EventNames = eventNames;
    }

    public ModelNameMap ForModel(ModelDecl model) => _models[model];

    public ServiceNameMap ForService(ServiceDecl service) => _services[service];

    public static DomainNameMap Build(DomainDecl domain, string domainCsName, string ns)
    {
        // All top-level type names in the domain namespace share one reservation set so models,
        // state enums, services, events, and generated helper types can never collide.
        var usedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!domain.Wirings.IsEmpty)
        {
            string dClean = NamingHelpers.StripLeadingAt(domainCsName);
            usedTypes.Add($"{dClean}WiringDescriptor");
            usedTypes.Add($"{dClean}Wirings");
        }

        var statefulModels = domain.Levels.SelectMany(l => l.Models)
            .Where(m => m.States is not null && !m.States.States.IsEmpty)
            .ToList();
        var allServices = domain.Levels.SelectMany(l => l.Services).ToList();

        // Reserve model class names first
        var modelClassNames = NamingHelpers.BuildUniqueIdentifierMap(
            statefulModels.Select(m => m.Name),
            usedTypes);
        foreach (string v in modelClassNames.Values)
        {
            string clean = NamingHelpers.StripLeadingAt(v);
            usedTypes.Add(clean);
            usedTypes.Add($"{clean}TransitionRule");
        }

        // Reserve state enum names across all models in the domain
        var enumRawByModel = new Dictionary<ModelDecl, string>();
        foreach (ModelDecl m in statefulModels)
        {
            enumRawByModel[m] = NamingHelpers.ResolveRawStateEnumName(m);
        }
        var enumNameByModel = new Dictionary<ModelDecl, string>();
        var enumKeyToAssigned = NamingHelpers.BuildUniqueIdentifierMap(
            statefulModels.Select(m => $"{m.Name}::{enumRawByModel[m]}"),
            usedTypes,
            baseNameSelector: key => NamingHelpers.ToPascalCase(key.Substring(key.IndexOf("::", StringComparison.Ordinal) + 2)),
            rawFallbackSelector: key => key.Substring(key.IndexOf("::", StringComparison.Ordinal) + 2));
        foreach (ModelDecl m in statefulModels)
        {
            string assigned = enumKeyToAssigned[$"{m.Name}::{enumRawByModel[m]}"];
            enumNameByModel[m] = assigned;
            string clean = NamingHelpers.StripLeadingAt(assigned);
            usedTypes.Add(clean);
            usedTypes.Add($"{clean}Extensions");
        }

        // Reserve service names across all services in the domain
        var serviceKeys = allServices.Select((s, i) => $"{i}::{s.Name}").ToList();
        var serviceAssigned = NamingHelpers.BuildUniqueIdentifierMap(
            serviceKeys,
            usedTypes,
            baseNameSelector: key => NamingHelpers.ToPascalCase(key.Substring(key.IndexOf("::", StringComparison.Ordinal) + 2)),
            rawFallbackSelector: key => key.Substring(key.IndexOf("::", StringComparison.Ordinal) + 2));
        var services = new Dictionary<ServiceDecl, ServiceNameMap>();
        for (int i = 0; i < allServices.Count; i++)
        {
            ServiceDecl svc = allServices[i];
            string svcName = serviceAssigned[serviceKeys[i]];
            string clean = NamingHelpers.StripLeadingAt(svcName);
            usedTypes.Add($"{clean}OperationStatus");
            usedTypes.Add($"{clean}OperationDescriptor");
            usedTypes.Add($"{clean}OperationNotBuiltException");
            usedTypes.Add($"{clean}UnknownOperationException");
            usedTypes.Add($"{clean}Catalog");
            services[svc] = ServiceNameMap.Build(svc, svcName);
        }

        // Collect all emitted event names across the domain
        var rawEvents = new List<string>();
        var expandedByModel = new Dictionary<ModelDecl, EquatableArray<TransitionDecl>>();
        foreach (ModelDecl m in statefulModels)
        {
            var expanded = KernelDslExpander.ExpandTransitions(m);
            expandedByModel[m] = expanded;
            foreach (TransitionDecl t in expanded)
            {
                foreach (NameRef ev in t.Emits)
                {
                    rawEvents.Add(ev.Name);
                }
            }
        }
        var eventNames = NamingHelpers.BuildUniqueIdentifierMap(rawEvents, usedTypes);
        foreach (string v in eventNames.Values)
        {
            usedTypes.Add(NamingHelpers.StripLeadingAt(v));
        }

        var models = new Dictionary<ModelDecl, ModelNameMap>();
        foreach (ModelDecl m in statefulModels)
        {
            models[m] = ModelNameMap.Build(m, modelClassNames[m.Name], enumNameByModel[m], expandedByModel[m]);
        }

        return new DomainNameMap(domainCsName, ns, models, services, eventNames);
    }
}

internal sealed class ModelNameMap
{
    public string ClassName { get; }
    public string EnumName { get; }
    public string StatePropertyName { get; }
    public EquatableArray<TransitionDecl> ExpandedTransitions { get; }
    public Dictionary<string, string> StateMembers { get; }
    public Dictionary<string, string> TriggerMethods { get; }
    public Dictionary<string, string> GuardSuffixes { get; }
    public Dictionary<string, string> ActionSuffixes { get; }

    private ModelNameMap(
        string className,
        string enumName,
        string statePropertyName,
        EquatableArray<TransitionDecl> expandedTransitions,
        Dictionary<string, string> stateMembers,
        Dictionary<string, string> triggerMethods,
        Dictionary<string, string> guardSuffixes,
        Dictionary<string, string> actionSuffixes)
    {
        ClassName = className;
        EnumName = enumName;
        StatePropertyName = statePropertyName;
        ExpandedTransitions = expandedTransitions;
        StateMembers = stateMembers;
        TriggerMethods = triggerMethods;
        GuardSuffixes = guardSuffixes;
        ActionSuffixes = actionSuffixes;
    }

    public static ModelNameMap Build(
        ModelDecl model,
        string className,
        string enumName,
        EquatableArray<TransitionDecl> expanded)
    {
        var stateMembers = NamingHelpers.BuildUniqueIdentifierMap(model.States!.States.Select(s => s.Name));

        string stateProp = NamingHelpers.ResolveStatePropertyName(model);
        var reservedClassMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            NamingHelpers.StripLeadingAt(className),
            NamingHelpers.StripLeadingAt(stateProp),
            "CurrentState",
            "EmittedEvents",
            "TransitionTable",
            "AllowedTargets",
            "OnTransitioned"
        };

        var triggers = expanded.Select(t => t.Trigger).Distinct(StringComparer.Ordinal).ToList();
        var triggerMethods = NamingHelpers.BuildUniqueIdentifierMap(triggers, reservedClassMembers);
        foreach (string v in triggerMethods.Values)
        {
            reservedClassMembers.Add(NamingHelpers.StripLeadingAt(v));
        }

        var guards = expanded
            .Where(t => NamingHelpers.IsSingleIdentifier(t.Condition))
            .Select(t => t.Condition!.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();
        var guardRawMap = NamingHelpers.BuildUniqueIdentifierMap(guards);
        var guardSuffixes = guardRawMap.ToDictionary(
            kv => kv.Key,
            kv => NamingHelpers.StripLeadingAt(kv.Value),
            StringComparer.Ordinal);

        var actions = expanded
            .SelectMany(t => t.Actions)
            .Select(a => a.Name)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();
        var actionRawMap = NamingHelpers.BuildUniqueIdentifierMap(actions);
        var actionSuffixes = actionRawMap.ToDictionary(
            kv => kv.Key,
            kv => NamingHelpers.StripLeadingAt(kv.Value),
            StringComparer.Ordinal);

        return new ModelNameMap(
            className,
            enumName,
            stateProp,
            expanded,
            stateMembers,
            triggerMethods,
            guardSuffixes,
            actionSuffixes);
    }
}

internal sealed class ServiceNameMap
{
    public string ServiceName { get; }
    public Dictionary<string, string> OperationSuffixes { get; }

    private ServiceNameMap(string serviceName, Dictionary<string, string> operationSuffixes)
    {
        ServiceName = serviceName;
        OperationSuffixes = operationSuffixes;
    }

    public static ServiceNameMap Build(ServiceDecl service, string serviceName)
    {
        var raw = NamingHelpers.BuildUniqueIdentifierMap(service.Operations.Select(o => o.Name));
        var suffixes = raw.ToDictionary(
            kv => kv.Key,
            kv => NamingHelpers.StripLeadingAt(kv.Value),
            StringComparer.Ordinal);
        return new ServiceNameMap(serviceName, suffixes);
    }
}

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

    public static string EscapeIfKeyword(string identifier) =>
        CSharpKeywords.Contains(identifier) ? "@" + identifier : identifier;

    public static string StripLeadingAt(string identifier) =>
        identifier.StartsWith("@", StringComparison.Ordinal) ? identifier.Substring(1) : identifier;

    /// <summary>
    /// Deterministically maps a set of distinct raw DSL keys into collision-free C# identifiers.
    /// Non-colliding identifiers keep their clean <see cref="ToPascalCase"/> name; colliding identifiers
    /// are disambiguated deterministically using case-insensitive reservation (protecting C# symbols,
    /// Roslyn <c>AddSource</c> hintNames, and Windows NTFS filenames simultaneously).
    /// </summary>
    public static Dictionary<string, string> BuildUniqueIdentifierMap(
        IEnumerable<string> rawKeys,
        IEnumerable<string>? reservedNames = null,
        Func<string, string>? baseNameSelector = null,
        Func<string, string>? rawFallbackSelector = null)
    {
        baseNameSelector ??= ToPascalCase;
        rawFallbackSelector ??= static s => s;

        var distinct = new List<string>();
        var seenRaw = new HashSet<string>(StringComparer.Ordinal);
        foreach (string raw in rawKeys)
        {
            if (seenRaw.Add(raw))
            {
                distinct.Add(raw);
            }
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (reservedNames is not null)
        {
            foreach (string r in reservedNames)
            {
                used.Add(StripLeadingAt(r));
            }
        }

        var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in distinct)
        {
            string baseKey = StripLeadingAt(baseNameSelector(raw));
            if (!groups.TryGetValue(baseKey, out List<string>? list))
            {
                list = new List<string>();
                groups[baseKey] = list;
            }
            list.Add(raw);
        }

        var map = new Dictionary<string, string>(StringComparer.Ordinal);

        // Pass 1: assign non-colliding groups their clean PascalCase name.
        foreach (string raw in distinct)
        {
            string pascal = baseNameSelector(raw);
            string baseKey = StripLeadingAt(pascal);
            if (groups[baseKey].Count == 1 && used.Add(baseKey))
            {
                map[raw] = pascal;
            }
        }

        // Pass 1b: inside colliding groups, give exact verbatim PascalCase matches first claim.
        foreach (string raw in distinct)
        {
            if (map.ContainsKey(raw))
            {
                continue;
            }
            string pascal = baseNameSelector(raw);
            string baseKey = StripLeadingAt(pascal);
            string fallbackRaw = rawFallbackSelector(raw);
            if (string.Equals(fallbackRaw, baseKey, StringComparison.Ordinal) && used.Add(baseKey))
            {
                map[raw] = pascal;
            }
        }

        // Pass 2: deterministically disambiguate remaining colliding or reserved names.
        foreach (string raw in distinct)
        {
            if (map.ContainsKey(raw))
            {
                continue;
            }

            string pascal = baseNameSelector(raw);
            string baseKey = StripLeadingAt(pascal);
            string rawKey = StripLeadingAt(rawFallbackSelector(raw));

            if (IsSingleIdentifier(rawKey) && used.Add(rawKey))
            {
                map[raw] = EscapeIfKeyword(rawKey);
                continue;
            }

            int suffix = 2;
            while (true)
            {
                string candidate = $"{baseKey}_{suffix}";
                if (used.Add(candidate))
                {
                    map[raw] = EscapeIfKeyword(candidate);
                    break;
                }
                suffix++;
            }
        }

        return map;
    }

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

    public static string ResolveRawStateEnumName(ModelDecl model)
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
                    return t;
                }
            }
        }
        return $"{model.Name}_State";
    }

    public static string ResolveStatePropertyName(ModelDecl model) =>
        model.States?.StateFieldName is not null
            ? ToPascalCase(model.States.StateFieldName)
            : "State";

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
