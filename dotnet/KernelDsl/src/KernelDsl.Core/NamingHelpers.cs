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
/// Single case-insensitive collision domain for a C# scope (namespace, class, enum, test class, or emitted hint-name set).
/// Guarantees that every symbol or filename reserved in the scope is unique even under case-insensitive rules
/// (Roslyn <c>AddSource</c> hintNames and Windows NTFS filenames).
/// </summary>
internal sealed class SymbolScope
{
    private readonly HashSet<string> _used;

    public SymbolScope(IEnumerable<string>? reserved = null)
    {
        _used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (reserved is not null)
        {
            foreach (string r in reserved)
            {
                _used.Add(NamingHelpers.StripLeadingAt(r));
            }
        }
    }

    public bool TryReserveExact(string name) => _used.Add(NamingHelpers.StripLeadingAt(name));

    public string Reserve(string preferredIdentifier, string? rawFallback = null)
    {
        string cleanPreferred = NamingHelpers.StripLeadingAt(preferredIdentifier);
        if (cleanPreferred.Length == 0)
        {
            cleanPreferred = "Item";
        }
        if (_used.Add(cleanPreferred))
        {
            return NamingHelpers.EscapeIfKeyword(cleanPreferred);
        }

        if (rawFallback is not null)
        {
            string cleanFallback = NamingHelpers.StripLeadingAt(rawFallback);
            if (NamingHelpers.IsSingleIdentifier(cleanFallback) && _used.Add(cleanFallback))
            {
                return NamingHelpers.EscapeIfKeyword(cleanFallback);
            }
        }

        int suffix = 2;
        while (true)
        {
            string candidate = $"{cleanPreferred}_{suffix}";
            if (_used.Add(candidate))
            {
                return NamingHelpers.EscapeIfKeyword(candidate);
            }
            suffix++;
        }
    }

    public string ReservePrefixed(string prefix, string preferredSuffix, string? rawFallbackSuffix = null)
    {
        string cleanPreferred = $"{prefix}{NamingHelpers.StripLeadingAt(preferredSuffix)}";
        if (_used.Add(cleanPreferred))
        {
            return cleanPreferred;
        }

        if (rawFallbackSuffix is not null)
        {
            string cleanFallback = $"{prefix}{NamingHelpers.StripLeadingAt(rawFallbackSuffix)}";
            if (NamingHelpers.IsSingleIdentifier(cleanFallback) && _used.Add(cleanFallback))
            {
                return cleanFallback;
            }
        }

        int suffix = 2;
        while (true)
        {
            string candidate = $"{cleanPreferred}_{suffix}";
            if (_used.Add(candidate))
            {
                return candidate;
            }
            suffix++;
        }
    }

    public string ReserveFileName(string stem, string extension)
    {
        string candidate = $"{stem}{extension}";
        if (_used.Add(candidate))
        {
            return candidate;
        }
        int suffix = 2;
        while (true)
        {
            string numbered = $"{stem}_{suffix}{extension}";
            if (_used.Add(numbered))
            {
                return numbered;
            }
            suffix++;
        }
    }
}

internal sealed record GuardSymbolNames(
    string PropertyName,
    string WithArgsPropertyName,
    string PartialHookName,
    string EvaluatorName);

internal sealed record ActionSymbolNames(string PropertyName, string PartialHookName, string InvokerName);

internal sealed record TriggerParameter(string RawName, string CsName, bool IsRequired);

internal sealed record TriggerSignature(
    string MethodName,
    bool IsMultiTarget,
    IReadOnlyList<TriggerParameter> Parameters);

/// <summary>
/// Shared, collision-free C# identifier mapping coordinated across ALL input <see cref="KernelDocument"/>s
/// in a compilation/CLI batch, consumed identically by <see cref="CSharpCodeEmitter"/> and <see cref="TestSuiteEmitter"/>.
/// Every emitted namespace, child test namespace, type, member, enum value, helper type, and filename is reserved through
/// a unified <see cref="SymbolScope"/> so CS0076/CS0101/CS0102/CS0111/CS0114/CS0138/CS0426/CS0542/CS8785 are impossible.
/// </summary>
internal sealed class CompilationNameMap
{
    private readonly Dictionary<(int DocIndex, int DomainIndex), DomainNameMap> _domains;

    private CompilationNameMap(Dictionary<(int DocIndex, int DomainIndex), DomainNameMap> domains) => _domains = domains;

    public DomainNameMap ForDomain(int docIndex, int domainIndex) => _domains[(docIndex, domainIndex)];

    public static CompilationNameMap Build(IReadOnlyList<KernelDocument> documents, EmitOptions? options)
    {
        var domainScope = new SymbolScope();
        var entries = new List<(int DocIndex, int DomainIndex, DomainDecl Domain, string Key)>();
        for (int docIdx = 0; docIdx < documents.Count; docIdx++)
        {
            KernelDocument doc = documents[docIdx];
            for (int domIdx = 0; domIdx < doc.Domains.Count; domIdx++)
            {
                DomainDecl dom = doc.Domains[domIdx];
                entries.Add((docIdx, domIdx, dom, $"{docIdx}:{domIdx}::{dom.Name}"));
            }
        }

        var domainIds = NamingHelpers.ReserveGroupInScope(
            entries.Select(e => e.Key),
            domainScope,
            baseNameSelector: key => NamingHelpers.ToPascalCase(ExtractSuffix(key)),
            rawFallbackSelector: ExtractSuffix);

        var map = new Dictionary<(int DocIndex, int DomainIndex), DomainNameMap>();
        foreach (var (docIdx, domIdx, dom, key) in entries)
        {
            string domainCs = domainIds[key];
            string domainNs = options?.RootNamespace is not null && !string.IsNullOrWhiteSpace(options.RootNamespace)
                ? $"{options.RootNamespace.Trim()}.{NamingHelpers.StripLeadingAt(domainCs)}"
                : $"Everapp.Generated.{NamingHelpers.StripLeadingAt(domainCs)}";
            map[(docIdx, domIdx)] = DomainNameMap.Build(dom, domainCs, domainNs);
        }

        return new CompilationNameMap(map);
    }

    internal static string ExtractSuffix(string key) =>
        key.Substring(key.IndexOf("::", StringComparison.Ordinal) + 2);
}

internal sealed class DomainNameMap
{
    public string DomainName { get; }
    public string Namespace { get; }
    public string TestNamespace { get; }
    public string? WiringDescriptorName { get; }
    public string? WiringsClassName { get; }
    private readonly Dictionary<ModelDecl, ModelNameMap> _models;
    private readonly Dictionary<ServiceDecl, ServiceNameMap> _services;
    public Dictionary<string, string> EventNames { get; }

    private DomainNameMap(
        string domainName,
        string ns,
        string testNamespace,
        string? wiringDescriptorName,
        string? wiringsClassName,
        Dictionary<ModelDecl, ModelNameMap> models,
        Dictionary<ServiceDecl, ServiceNameMap> services,
        Dictionary<string, string> eventNames)
    {
        DomainName = domainName;
        Namespace = ns;
        TestNamespace = testNamespace;
        WiringDescriptorName = wiringDescriptorName;
        WiringsClassName = wiringsClassName;
        _models = models;
        _services = services;
        EventNames = eventNames;
    }

    public ModelNameMap ForModel(ModelDecl model) => _models[model];

    public ServiceNameMap ForService(ServiceDecl service) => _services[service];

    public static DomainNameMap Build(DomainDecl domain, string domainCsName, string ns)
    {
        // ONE shared collision domain for EVERY top-level type AND child namespace segment emitted in `ns`:
        // model classes, transition-rule records, state enums, enum extensions,
        // service helper types (5 per service), event records, wiring types, and the child Tests namespace.
        var typeScope = new SymbolScope();

        var statefulModels = domain.Levels.SelectMany(l => l.Models)
            .Where(m => m.States is not null && !m.States.States.IsEmpty)
            .ToList();
        var allServices = domain.Levels.SelectMany(l => l.Services).ToList();

        // 1. Reserve primary model class names first so user-declared models keep their natural names.
        var modelKeys = statefulModels.Select((m, i) => $"{i}::{m.Name}").ToList();
        var modelClassByKey = NamingHelpers.ReserveGroupInScope(
            modelKeys,
            typeScope,
            baseNameSelector: key => NamingHelpers.ToPascalCase(CompilationNameMap.ExtractSuffix(key)),
            rawFallbackSelector: CompilationNameMap.ExtractSuffix);

        // 2. Reserve each model's state enum name in the SAME namespace scope.
        var enumRawByModel = new Dictionary<ModelDecl, string>();
        foreach (ModelDecl m in statefulModels)
        {
            enumRawByModel[m] = NamingHelpers.ResolveRawStateEnumName(m);
        }
        var enumKeys = statefulModels.Select((m, i) => $"{i}::{enumRawByModel[m]}").ToList();
        var enumNameByKey = NamingHelpers.ReserveGroupInScope(
            enumKeys,
            typeScope,
            baseNameSelector: key => NamingHelpers.ToPascalCase(CompilationNameMap.ExtractSuffix(key)),
            rawFallbackSelector: CompilationNameMap.ExtractSuffix);

        // 3. Reserve every model's generated helper types (TransitionRule record + Enum Extensions class).
        var ruleRecordByModel = new Dictionary<ModelDecl, string>();
        var enumExtByModel = new Dictionary<ModelDecl, string>();
        for (int i = 0; i < statefulModels.Count; i++)
        {
            ModelDecl m = statefulModels[i];
            string modelClean = NamingHelpers.StripLeadingAt(modelClassByKey[modelKeys[i]]);
            string enumClean = NamingHelpers.StripLeadingAt(enumNameByKey[enumKeys[i]]);
            ruleRecordByModel[m] = typeScope.Reserve($"{modelClean}TransitionRule");
            enumExtByModel[m] = typeScope.Reserve($"{enumClean}Extensions");
        }

        // 4. Reserve all 5 generated helper types per service in the SAME namespace scope.
        var serviceBaseNames = NamingHelpers.ReserveGroupInScope(
            allServices.Select((s, i) => $"{i}::{s.Name}"),
            new SymbolScope(),
            baseNameSelector: key => NamingHelpers.ToPascalCase(CompilationNameMap.ExtractSuffix(key)),
            rawFallbackSelector: CompilationNameMap.ExtractSuffix);
        var services = new Dictionary<ServiceDecl, ServiceNameMap>();
        for (int i = 0; i < allServices.Count; i++)
        {
            ServiceDecl svc = allServices[i];
            string svcStem = NamingHelpers.StripLeadingAt(serviceBaseNames[$"{i}::{svc.Name}"]);
            string statusEnum = typeScope.Reserve($"{svcStem}OperationStatus");
            string descriptor = typeScope.Reserve($"{svcStem}OperationDescriptor");
            string notBuiltEx = typeScope.Reserve($"{svcStem}OperationNotBuiltException");
            string unknownOpEx = typeScope.Reserve($"{svcStem}UnknownOperationException");
            string catalogClass = typeScope.Reserve($"{svcStem}Catalog");
            services[svc] = ServiceNameMap.Build(svc, svcStem, statusEnum, descriptor, notBuiltEx, unknownOpEx, catalogClass);
        }

        // 5. Reserve all emitted event record names in the SAME namespace scope.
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
        var eventNames = NamingHelpers.ReserveGroupInScope(rawEvents, typeScope);

        // 6. Reserve wiring helper types in the SAME namespace scope.
        string? wiringDescriptorName = null;
        string? wiringsClassName = null;
        if (!domain.Wirings.IsEmpty)
        {
            string dClean = NamingHelpers.StripLeadingAt(domainCsName);
            wiringDescriptorName = typeScope.Reserve($"{dClean}WiringDescriptor");
            wiringsClassName = typeScope.Reserve($"{dClean}Wirings");
        }

        // 7. Reserve child test namespace segment in the SAME namespace scope so `model Tests`
        //    never collides with `namespace <ns>.Tests` (prevents CS0101).
        string testNsSegment = NamingHelpers.StripLeadingAt(typeScope.Reserve("Tests"));
        string testNamespace = $"{ns}.{testNsSegment}";

        var models = new Dictionary<ModelDecl, ModelNameMap>();
        for (int i = 0; i < statefulModels.Count; i++)
        {
            ModelDecl m = statefulModels[i];
            models[m] = ModelNameMap.Build(
                m,
                modelClassByKey[modelKeys[i]],
                ruleRecordByModel[m],
                enumNameByKey[enumKeys[i]],
                enumExtByModel[m],
                expandedByModel[m]);
        }

        return new DomainNameMap(
            domainCsName,
            ns,
            testNamespace,
            wiringDescriptorName,
            wiringsClassName,
            models,
            services,
            eventNames);
    }
}

internal sealed class ModelNameMap
{
    public string ClassName { get; }
    public string RuleRecordName { get; }
    public string EnumName { get; }
    public string EnumExtensionsName { get; }
    public string StatePropertyName { get; }
    public string? CurrentStateAliasName { get; }
    public EquatableArray<TransitionDecl> ExpandedTransitions { get; }
    public Dictionary<string, string> StateMembers { get; }
    public Dictionary<string, TriggerSignature> Triggers { get; }
    public Dictionary<string, GuardSymbolNames> Guards { get; }
    public Dictionary<string, ActionSymbolNames> Actions { get; }

    private ModelNameMap(
        string className,
        string ruleRecordName,
        string enumName,
        string enumExtensionsName,
        string statePropertyName,
        string? currentStateAliasName,
        EquatableArray<TransitionDecl> expandedTransitions,
        Dictionary<string, string> stateMembers,
        Dictionary<string, TriggerSignature> triggers,
        Dictionary<string, GuardSymbolNames> guards,
        Dictionary<string, ActionSymbolNames> actions)
    {
        ClassName = className;
        RuleRecordName = ruleRecordName;
        EnumName = enumName;
        EnumExtensionsName = enumExtensionsName;
        StatePropertyName = statePropertyName;
        CurrentStateAliasName = currentStateAliasName;
        ExpandedTransitions = expandedTransitions;
        StateMembers = stateMembers;
        Triggers = triggers;
        Guards = guards;
        Actions = actions;
    }

    public static ModelNameMap Build(
        ModelDecl model,
        string className,
        string ruleRecordName,
        string enumName,
        string enumExtensionsName,
        EquatableArray<TransitionDecl> expanded)
    {
        var enumScope = new SymbolScope(NamingHelpers.ReservedEnumMembers);
        var stateMembers = NamingHelpers.ReserveGroupInScope(model.States!.States.Select(s => s.Name), enumScope);

        var reservedClassMembers = new List<string>(NamingHelpers.InheritedObjectMembers)
        {
            NamingHelpers.StripLeadingAt(className),
            "_emittedEvents",
            "EmptyTriggerArguments",
            "CurrentTriggerArguments",
            "EmittedEvents",
            "TransitionTable",
            "AllowedTargets",
            "OnTransitioned"
        };
        var memberScope = new SymbolScope(reservedClassMembers);

        string desiredStateProp = NamingHelpers.ResolveStatePropertyName(model);
        string stateProp = memberScope.Reserve(desiredStateProp, model.States.StateFieldName);
        string? currentStateAlias = memberScope.TryReserveExact("CurrentState") ? "CurrentState" : null;

        // Group transitions by trigger to determine multi-target status and preserved parameter lists.
        var triggerGroups = new Dictionary<string, List<TransitionDecl>>(StringComparer.Ordinal);
        var triggerOrder = new List<string>();
        foreach (TransitionDecl t in expanded)
        {
            if (!triggerGroups.TryGetValue(t.Trigger, out List<TransitionDecl>? list))
            {
                list = new List<TransitionDecl>();
                triggerGroups[t.Trigger] = list;
                triggerOrder.Add(t.Trigger);
            }
            list.Add(t);
        }

        var triggerMethodNames = NamingHelpers.ReserveGroupInScope(triggerOrder, memberScope);
        var triggers = new Dictionary<string, TriggerSignature>(StringComparer.Ordinal);
        foreach (string trig in triggerOrder)
        {
            List<TransitionDecl> rows = triggerGroups[trig];
            bool isMultiTarget = CSharpCodeEmitter.IsMultiTargetTrigger(rows);

            // Preserve trigger parameters (ordered distinct names across rows, disambiguated against locals).
            // Parameters declared on EVERY transition row for this trigger are required (`object? param`);
            // parameters declared only on a subset of rows are optional (`object? param = null`) and emitted after
            // all required parameters so C# parameter ordering rules (CS1737) are always satisfied.
            var paramScope = new SymbolScope(isMultiTarget
                ? new[] { "target", "previous", "triggerArgs", "previousArgs" }
                : new[] { "previous", "triggerArgs", "previousArgs" });
            var rawParams = new List<string>();
            var seenParams = new HashSet<string>(StringComparer.Ordinal);
            foreach (TransitionDecl row in rows)
            {
                foreach (NameRef p in row.Parameters)
                {
                    if (seenParams.Add(p.Name))
                    {
                        rawParams.Add(p.Name);
                    }
                }
            }
            var requiredRaw = new List<string>();
            var optionalRaw = new List<string>();
            foreach (string rawParam in rawParams)
            {
                bool onEveryRow = rows.All(r => r.Parameters.Any(p => string.Equals(p.Name, rawParam, StringComparison.Ordinal)));
                if (onEveryRow)
                {
                    requiredRaw.Add(rawParam);
                }
                else
                {
                    optionalRaw.Add(rawParam);
                }
            }
            var csParams = new List<TriggerParameter>(rawParams.Count);
            foreach (string rawParam in requiredRaw)
            {
                string camel = NamingHelpers.ToCamelCase(rawParam);
                csParams.Add(new TriggerParameter(rawParam, paramScope.Reserve(camel, rawParam), IsRequired: true));
            }
            foreach (string rawParam in optionalRaw)
            {
                string camel = NamingHelpers.ToCamelCase(rawParam);
                csParams.Add(new TriggerParameter(rawParam, paramScope.Reserve(camel, rawParam), IsRequired: false));
            }

            triggers[trig] = new TriggerSignature(triggerMethodNames[trig], isMultiTarget, csParams);
        }

        // Reserve complete emitted guard member names (Guard*, Guard*WithArgs, OnCheck*, Evaluate*) for EVERY
        // non-empty condition — BOTH single-identifier predicates AND complex expressions (e.g. `amount > 0`).
        var guardKeys = expanded
            .Where(t => !string.IsNullOrWhiteSpace(t.Condition))
            .Select(t => t.Condition!.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();
        var guards = new Dictionary<string, GuardSymbolNames>(StringComparer.Ordinal);
        foreach (string rawGuard in guardKeys)
        {
            string baseSuffix = NamingHelpers.ConditionToIdentifierSuffix(rawGuard);
            string? rawFallback = NamingHelpers.IsSingleIdentifier(rawGuard) ? rawGuard : null;
            string propName = memberScope.ReservePrefixed("Guard", baseSuffix, rawFallback);
            string withArgsPropName = memberScope.ReservePrefixed("Guard", $"{baseSuffix}WithArgs", rawFallback is null ? null : $"{rawFallback}WithArgs");
            string hookName = memberScope.ReservePrefixed("OnCheck", baseSuffix, rawFallback);
            string evalName = memberScope.ReservePrefixed("Evaluate", baseSuffix, rawFallback);
            guards[rawGuard] = new GuardSymbolNames(propName, withArgsPropName, hookName, evalName);
        }

        // Reserve complete emitted action member names (Action*, OnDo*, Invoke*) in the SAME member scope.
        var actionKeys = expanded
            .SelectMany(t => t.Actions)
            .Select(a => a.Name)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();
        var actions = new Dictionary<string, ActionSymbolNames>(StringComparer.Ordinal);
        foreach (string rawAction in actionKeys)
        {
            string baseSuffix = NamingHelpers.StripLeadingAt(NamingHelpers.ToPascalCase(rawAction));
            string propName = memberScope.ReservePrefixed("Action", baseSuffix, rawAction);
            string hookName = memberScope.ReservePrefixed("OnDo", baseSuffix, rawAction);
            string invokeName = memberScope.ReservePrefixed("Invoke", baseSuffix, rawAction);
            actions[rawAction] = new ActionSymbolNames(propName, hookName, invokeName);
        }

        return new ModelNameMap(
            className,
            ruleRecordName,
            enumName,
            enumExtensionsName,
            stateProp,
            currentStateAlias,
            expanded,
            stateMembers,
            triggers,
            guards,
            actions);
    }
}

internal sealed class ServiceNameMap
{
    public string ServiceStem { get; }
    public string StatusEnumName { get; }
    public string DescriptorName { get; }
    public string NotBuiltExceptionName { get; }
    public string UnknownOperationExceptionName { get; }
    public string CatalogClassName { get; }
    public Dictionary<string, string> OperationSuffixes { get; }

    private ServiceNameMap(
        string serviceStem,
        string statusEnumName,
        string descriptorName,
        string notBuiltExceptionName,
        string unknownOperationExceptionName,
        string catalogClassName,
        Dictionary<string, string> operationSuffixes)
    {
        ServiceStem = serviceStem;
        StatusEnumName = statusEnumName;
        DescriptorName = descriptorName;
        NotBuiltExceptionName = notBuiltExceptionName;
        UnknownOperationExceptionName = unknownOperationExceptionName;
        CatalogClassName = catalogClassName;
        OperationSuffixes = operationSuffixes;
    }

    public static ServiceNameMap Build(
        ServiceDecl service,
        string serviceStem,
        string statusEnumName,
        string descriptorName,
        string notBuiltExceptionName,
        string unknownOperationExceptionName,
        string catalogClassName)
    {
        var opScope = new SymbolScope();
        var raw = NamingHelpers.ReserveGroupInScope(service.Operations.Select(o => o.Name), opScope);
        var suffixes = raw.ToDictionary(
            kv => kv.Key,
            kv => NamingHelpers.StripLeadingAt(kv.Value),
            StringComparer.Ordinal);
        return new ServiceNameMap(
            serviceStem,
            statusEnumName,
            descriptorName,
            notBuiltExceptionName,
            unknownOperationExceptionName,
            catalogClassName,
            suffixes);
    }
}

internal static class NamingHelpers
{
    internal static readonly string[] ReservedEnumMembers = { "value__" };

    internal static readonly string[] InheritedObjectMembers =
    {
        "Equals",
        "Finalize",
        "GetHashCode",
        "GetType",
        "MemberwiseClone",
        "ReferenceEquals",
        "ToString"
    };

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
        string pascal = StripLeadingAt(ToPascalCase(identifier));
        if (string.IsNullOrEmpty(pascal))
        {
            return pascal;
        }
        string camel = char.ToLowerInvariant(pascal[0]) + pascal.Substring(1);
        return EscapeIfKeyword(camel);
    }

    /// <summary>
    /// Converts any non-empty condition expression (named predicate or arbitrary expression such as
    /// <c>amount &gt; 0</c>) into a clean, deterministic PascalCase identifier suffix.
    /// </summary>
    public static string ConditionToIdentifierSuffix(string condition)
    {
        string trimmed = condition.Trim();
        if (IsSingleIdentifier(trimmed))
        {
            return StripLeadingAt(ToPascalCase(trimmed));
        }

        var sb = new StringBuilder(trimmed.Length + 8);
        int i = 0;
        bool upperNext = true;
        while (i < trimmed.Length)
        {
            char c = trimmed[i];
            if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
            {
                sb.Append(upperNext ? char.ToUpperInvariant(c) : c);
                upperNext = false;
                i++;
                continue;
            }

            string? opWord = null;
            if (i + 1 < trimmed.Length)
            {
                string two = trimmed.Substring(i, 2);
                opWord = two switch
                {
                    ">=" => "Gte",
                    "<=" => "Lte",
                    "==" => "Eq",
                    "!=" => "Neq",
                    "&&" => "And",
                    "||" => "Or",
                    _ => null
                };
                if (opWord is not null)
                {
                    sb.Append(opWord);
                    upperNext = true;
                    i += 2;
                    continue;
                }
            }

            opWord = c switch
            {
                '>' => "Gt",
                '<' => "Lt",
                '!' => "Not",
                '=' => "Eq",
                '+' => "Plus",
                '-' => "Minus",
                '*' => "Mul",
                '/' => "Div",
                '%' => "Mod",
                _ => null
            };
            if (opWord is not null)
            {
                sb.Append(opWord);
            }
            upperNext = true;
            i++;
        }

        string result = sb.ToString();
        if (result.Length == 0)
        {
            return "Condition";
        }
        if (result[0] >= '0' && result[0] <= '9')
        {
            result = "Cond" + result;
        }
        return result;
    }

    public static string EscapeIfKeyword(string identifier) =>
        CSharpKeywords.Contains(identifier) ? "@" + identifier : identifier;

    public static string StripLeadingAt(string identifier) =>
        identifier.StartsWith("@", StringComparison.Ordinal) ? identifier.Substring(1) : identifier;

    public static Dictionary<string, string> ReserveGroupInScope(
        IEnumerable<string> rawKeys,
        SymbolScope scope,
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

        foreach (string raw in distinct)
        {
            string pascal = baseNameSelector(raw);
            string baseKey = StripLeadingAt(pascal);
            if (groups[baseKey].Count == 1 && scope.TryReserveExact(baseKey))
            {
                map[raw] = pascal;
            }
        }

        foreach (string raw in distinct)
        {
            if (map.ContainsKey(raw))
            {
                continue;
            }
            string pascal = baseNameSelector(raw);
            string baseKey = StripLeadingAt(pascal);
            string fallbackRaw = rawFallbackSelector(raw);
            if (string.Equals(fallbackRaw, baseKey, StringComparison.Ordinal) && scope.TryReserveExact(baseKey))
            {
                map[raw] = pascal;
            }
        }

        foreach (string raw in distinct)
        {
            if (map.ContainsKey(raw))
            {
                continue;
            }
            string pascal = baseNameSelector(raw);
            string fallbackRaw = rawFallbackSelector(raw);
            map[raw] = scope.Reserve(pascal, fallbackRaw);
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
