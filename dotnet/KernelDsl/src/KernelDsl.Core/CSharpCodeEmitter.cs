using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

#if KERNEL_DSL_EMBEDDED
namespace Everapp.KernelDsl.Embedded;
#else
namespace Everapp.KernelDsl;
#endif

/// <summary>
/// Emits deterministic, pure-LF, collision-free C# 13 source files from one or more validated
/// Kernel DSL v1.3 <see cref="KernelDocument"/>s using Roslyn <c>SyntaxFactory</c> and
/// <c>NormalizeWhitespace(eol: "\n")</c>.
/// All framework references use <c>global::</c> so user-declared types (e.g. <c>emits Action</c>)
/// can never shadow <c>System.*</c> types.
/// </summary>
public static class CSharpCodeEmitter
{
    public static IReadOnlyList<GeneratedArtifact> Emit(KernelDocument document, EmitOptions? options = null) =>
        Emit(new[] { document }, options);

    public static IReadOnlyList<GeneratedArtifact> Emit(IReadOnlyList<KernelDocument> documents, EmitOptions? options = null)
    {
        var artifacts = new List<GeneratedArtifact>();
        var fileScope = new SymbolScope();
        CompilationNameMap compNames = CompilationNameMap.Build(documents, options);

        for (int docIdx = 0; docIdx < documents.Count; docIdx++)
        {
            KernelDocument document = documents[docIdx];
            for (int domIdx = 0; domIdx < document.Domains.Count; domIdx++)
            {
                DomainDecl domain = document.Domains[domIdx];
                DomainNameMap domainNames = compNames.ForDomain(docIdx, domIdx);
                string ns = domainNames.Namespace;
                string domainFilePrefix = NamingHelpers.StripLeadingAt(domainNames.DomainName);

                var emittedEventRawNames = new HashSet<string>(StringComparer.Ordinal);
                var orderedEventCsNames = new List<string>();

                foreach (LevelDecl level in domain.Levels)
                {
                    foreach (ModelDecl model in level.Models)
                    {
                        if (model.States is null || model.States.States.IsEmpty)
                        {
                            continue;
                        }

                        ModelNameMap modelNames = domainNames.ForModel(model);
                        artifacts.Add(EmitStateEnumFile(domain, domainFilePrefix, fileScope, model, modelNames, ns, document.FilePath));

                        foreach (TransitionDecl t in modelNames.ExpandedTransitions)
                        {
                            foreach (NameRef ev in t.Emits)
                            {
                                if (emittedEventRawNames.Add(ev.Name))
                                {
                                    orderedEventCsNames.Add(domainNames.EventNames[ev.Name]);
                                }
                            }
                        }

                        artifacts.Add(EmitModelFile(domain, domainFilePrefix, fileScope, domainNames, model, modelNames, ns, document.FilePath));
                    }

                    foreach (ServiceDecl service in level.Services)
                    {
                        ServiceNameMap svcNames = domainNames.ForService(service);
                        artifacts.Add(EmitServiceCatalogFile(domain, domainFilePrefix, fileScope, service, svcNames, ns, document.FilePath));
                    }
                }

                if (orderedEventCsNames.Count > 0)
                {
                    artifacts.Add(EmitDomainEventsFile(domain, domainFilePrefix, fileScope, orderedEventCsNames, ns, document.FilePath));
                }

                if (!domain.Wirings.IsEmpty)
                {
                    artifacts.Add(EmitDomainWiringsFile(domain, domainFilePrefix, fileScope, domainNames, ns, document.FilePath));
                }
            }
        }

        return artifacts;
    }

    private static GeneratedArtifact EmitStateEnumFile(
        DomainDecl domain,
        string domainFilePrefix,
        SymbolScope fileScope,
        ModelDecl model,
        ModelNameMap modelNames,
        string ns,
        string sourcePath)
    {
        string enumName = modelNames.EnumName;
        string enumClean = NamingHelpers.StripLeadingAt(enumName);
        var states = model.States!.States;
        var finalStates = new HashSet<string>(
            model.Finals.SelectMany(f => f.States).Select(s => s.Name),
            StringComparer.Ordinal);

        var enumMembers = states
            .Select(s => EnumMemberDeclaration(Identifier(modelNames.StateMembers[s.Name])))
            .ToArray();

        var members = new List<MemberDeclarationSyntax>
        {
            EnumDeclaration(enumName)
                .AddModifiers(Token(SyntaxKind.PublicKeyword))
                .AddMembers(enumMembers)
        };

        bool hasWireValues = states.Any(s => s.ValueKind != StateValueKind.Unspecified);
        var extMethods = new List<MemberDeclarationSyntax>();

        var isFinalBody = new StringBuilder();
        isFinalBody.Append($"public static bool IsFinal(this {enumName} state) => state switch\n{{\n");
        foreach (StateDecl s in states)
        {
            string member = modelNames.StateMembers[s.Name];
            string val = finalStates.Contains(s.Name) ? "true" : "false";
            isFinalBody.Append($"    {enumName}.{member} => {val},\n");
        }
        isFinalBody.Append("    _ => false\n};");
        extMethods.Add(ParseMemberDeclaration(isFinalBody.ToString())!);

        if (hasWireValues)
        {
            var toWire = new StringBuilder();
            toWire.Append($"public static string? ToWireValue(this {enumName} state) => state switch\n{{\n");
            foreach (StateDecl s in states)
            {
                string member = modelNames.StateMembers[s.Name];
                string rhs = s.ValueKind == StateValueKind.None
                    ? "null"
                    : NamingHelpers.EscapeStringLiteral(s.LiteralValue ?? "");
                toWire.Append($"    {enumName}.{member} => {rhs},\n");
            }
            toWire.Append($"    _ => throw new global::System.ArgumentOutOfRangeException(nameof(state), state, null)\n}};");
            extMethods.Add(ParseMemberDeclaration(toWire.ToString())!);

            var tryParse = new StringBuilder();
            tryParse.Append($"public static bool TryParseWireValue(string? wireValue, out {enumName} state)\n{{\n");
            StateDecl? noneState = states.FirstOrDefault(s => s.ValueKind == StateValueKind.None);
            if (noneState is not null)
            {
                tryParse.Append($"    if (wireValue is null)\n    {{\n        state = {enumName}.{modelNames.StateMembers[noneState.Name]};\n        return true;\n    }}\n");
            }
            else
            {
                tryParse.Append("    if (wireValue is null)\n    {\n        state = default;\n        return false;\n    }\n");
            }
            tryParse.Append("    switch (wireValue)\n    {\n");
            foreach (StateDecl s in states)
            {
                if (s.ValueKind == StateValueKind.Literal && s.LiteralValue is not null)
                {
                    string member = modelNames.StateMembers[s.Name];
                    tryParse.Append($"        case {NamingHelpers.EscapeStringLiteral(s.LiteralValue)}:\n");
                    tryParse.Append($"            state = {enumName}.{member};\n");
                    tryParse.Append("            return true;\n");
                }
            }
            tryParse.Append("        default:\n            state = default;\n            return false;\n    }\n}");
            extMethods.Add(ParseMemberDeclaration(tryParse.ToString())!);
        }

        members.Add(ClassDeclaration(modelNames.EnumExtensionsName)
            .AddModifiers(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.StaticKeyword))
            .AddMembers(extMethods.ToArray()));

        string content = FormatCompilationUnit(
            ns,
            Array.Empty<string>(),
            members,
            $"// <auto-generated/> Derived from {sourcePath} (domain {domain.Name}, model {model.Name}) — do not edit.");

        string fileName = fileScope.ReserveFileName($"{domainFilePrefix}.{enumClean}", ".g.cs");
        return new GeneratedArtifact(fileName, content);
    }

    private static GeneratedArtifact EmitModelFile(
        DomainDecl domain,
        string domainFilePrefix,
        SymbolScope fileScope,
        DomainNameMap domainNames,
        ModelDecl model,
        ModelNameMap modelNames,
        string ns,
        string sourcePath)
    {
        string modelName = modelNames.ClassName;
        string modelClean = NamingHelpers.StripLeadingAt(modelName);
        string enumName = modelNames.EnumName;
        string statePropName = modelNames.StatePropertyName;
        string initialMember = modelNames.StateMembers[model.EffectiveInitialState!];
        string ruleRecordName = modelNames.RuleRecordName;
        EquatableArray<TransitionDecl> expanded = modelNames.ExpandedTransitions;

        var topMembers = new List<MemberDeclarationSyntax>
        {
            ParseMemberDeclaration(
                $"public sealed record {ruleRecordName}({enumName} From, {enumName} To, string Trigger, string? Condition, {enumName}? ElseTarget, global::System.Collections.Generic.IReadOnlyList<string> Emits, global::System.Collections.Generic.IReadOnlyList<string> Actions);")!
        };

        var classMembers = new List<MemberDeclarationSyntax>
        {
            ParseMemberDeclaration($"public {enumName} {statePropName} {{ get; private set; }} = {enumName}.{initialMember};")!,
            ParseMemberDeclaration($"public {modelName}() : this({enumName}.{initialMember}) {{ }}")!,
            ParseMemberDeclaration($"public {modelName}({enumName} initialState) {{ this.{statePropName} = initialState; }}")!
        };

        if (modelNames.CurrentStateAliasName is not null)
        {
            classMembers.Add(ParseMemberDeclaration($"public {enumName} {modelNames.CurrentStateAliasName} => {statePropName};")!);
        }

        classMembers.Add(ParseMemberDeclaration("private static readonly global::System.Collections.Generic.IReadOnlyDictionary<string, object?> EmptyTriggerArguments = new global::System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(new global::System.Collections.Generic.Dictionary<string, object?>(global::System.StringComparer.Ordinal));")!);
        classMembers.Add(ParseMemberDeclaration("public global::System.Collections.Generic.IReadOnlyDictionary<string, object?> CurrentTriggerArguments { get; private set; } = EmptyTriggerArguments;")!);
        classMembers.Add(ParseMemberDeclaration("private readonly global::System.Collections.Generic.List<object> _emittedEvents = new();")!);
        classMembers.Add(ParseMemberDeclaration("public global::System.Collections.Generic.IReadOnlyList<object> EmittedEvents => _emittedEvents;")!);

        var tableSb = new StringBuilder();
        tableSb.Append($"public static global::System.Collections.Generic.IReadOnlyList<{ruleRecordName}> TransitionTable {{ get; }} = new {ruleRecordName}[]\n{{\n");
        foreach (TransitionDecl t in expanded)
        {
            string fromVal = $"{enumName}.{modelNames.StateMembers[t.Source]}";
            string toVal = $"{enumName}.{modelNames.StateMembers[t.Target]}";
            string trigLit = NamingHelpers.EscapeStringLiteral(t.Trigger);
            string condLit = t.Condition is null ? "null" : NamingHelpers.EscapeStringLiteral(t.Condition);
            string elseLit = t.ElseTarget is null ? "null" : $"{enumName}.{modelNames.StateMembers[t.ElseTarget]}";
            string emitsArr = t.Emits.IsEmpty
                ? "global::System.Array.Empty<string>()"
                : $"new string[] {{ {string.Join(", ", t.Emits.Select(e => NamingHelpers.EscapeStringLiteral(e.Name)))} }}";
            string actionsArr = t.Actions.IsEmpty
                ? "global::System.Array.Empty<string>()"
                : $"new string[] {{ {string.Join(", ", t.Actions.Select(a => NamingHelpers.EscapeStringLiteral(a.Name)))} }}";
            tableSb.Append($"    new {ruleRecordName}({fromVal}, {toVal}, {trigLit}, {condLit}, {elseLit}, {emitsArr}, {actionsArr}),\n");
        }
        tableSb.Append("};");
        classMembers.Add(ParseMemberDeclaration(tableSb.ToString())!);

        classMembers.Add(ParseMemberDeclaration(
            $$"""
            public global::System.Collections.Generic.IReadOnlyList<{{enumName}}> AllowedTargets(string trigger)
            {
                var results = new global::System.Collections.Generic.List<{{enumName}}>();
                foreach (var rule in TransitionTable)
                {
                    if (rule.From == {{statePropName}} && string.Equals(rule.Trigger, trigger, global::System.StringComparison.Ordinal))
                    {
                        if (!results.Contains(rule.To))
                        {
                            results.Add(rule.To);
                        }
                    }
                }
                return results;
            }
            """)!);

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

        foreach (string trigger in triggerOrder)
        {
            List<TransitionDecl> rows = triggerGroups[trigger];
            classMembers.Add(BuildTriggerMethod(domainNames, modelNames, trigger, rows));
        }

        foreach (var kv in modelNames.Guards)
        {
            GuardSymbolNames g = kv.Value;
            classMembers.Add(ParseMemberDeclaration($"public global::System.Func<bool>? {g.PropertyName} {{ get; set; }}")!);
            classMembers.Add(ParseMemberDeclaration($"public global::System.Func<global::System.Collections.Generic.IReadOnlyDictionary<string, object?>, bool>? {g.WithArgsPropertyName} {{ get; set; }}")!);
            classMembers.Add(ParseMemberDeclaration($"partial void {g.PartialHookName}(global::System.Collections.Generic.IReadOnlyDictionary<string, object?> args, ref bool allowed);")!);
            classMembers.Add(ParseMemberDeclaration(
                $$"""
                private bool {{g.EvaluatorName}}(global::System.Collections.Generic.IReadOnlyDictionary<string, object?> args)
                {
                    if ({{g.WithArgsPropertyName}} is not null)
                    {
                        return {{g.WithArgsPropertyName}}(args);
                    }
                    if ({{g.PropertyName}} is not null)
                    {
                        return {{g.PropertyName}}();
                    }
                    bool allowed = true;
                    {{g.PartialHookName}}(args, ref allowed);
                    return allowed;
                }
                """)!);
        }

        foreach (var kv in modelNames.Actions)
        {
            ActionSymbolNames a = kv.Value;
            classMembers.Add(ParseMemberDeclaration($"public global::System.Action? {a.PropertyName} {{ get; set; }}")!);
            classMembers.Add(ParseMemberDeclaration($"partial void {a.PartialHookName}();")!);
            classMembers.Add(ParseMemberDeclaration(
                $$"""
                private void {{a.InvokerName}}()
                {
                    {{a.PropertyName}}?.Invoke();
                    {{a.PartialHookName}}();
                }
                """)!);
        }

        classMembers.Add(ParseMemberDeclaration(
            $"partial void OnTransitioned(string trigger, {enumName} fromState, {enumName} toState);")!);

        topMembers.Add(ClassDeclaration(modelName)
            .AddModifiers(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.SealedKeyword), Token(SyntaxKind.PartialKeyword))
            .AddMembers(classMembers.ToArray()));

        string content = FormatCompilationUnit(
            ns,
            Array.Empty<string>(),
            topMembers,
            $"// <auto-generated/> Derived from {sourcePath} (domain {domain.Name}, model {model.Name}) — do not edit.");

        string fileName = fileScope.ReserveFileName($"{domainFilePrefix}.{modelClean}", ".g.cs");
        return new GeneratedArtifact(fileName, content);
    }

    internal static bool IsMultiTargetTrigger(IReadOnlyList<TransitionDecl> rows)
    {
        var seenSources = new HashSet<string>(StringComparer.Ordinal);
        foreach (TransitionDecl row in rows)
        {
            if (!seenSources.Add(row.Source))
            {
                return true;
            }
        }
        return false;
    }

    private static MemberDeclarationSyntax BuildTriggerMethod(
        DomainNameMap domainNames,
        ModelNameMap modelNames,
        string trigger,
        List<TransitionDecl> rows)
    {
        string enumName = modelNames.EnumName;
        string statePropName = modelNames.StatePropertyName;
        TriggerSignature sig = modelNames.Triggers[trigger];
        string methodName = sig.MethodName;
        var paramDecls = new List<string>();
        if (sig.IsMultiTarget)
        {
            paramDecls.Add($"{enumName} target");
        }
        foreach (TriggerParameter param in sig.Parameters)
        {
            paramDecls.Add(param.IsRequired ? $"object? {param.CsName}" : $"object? {param.CsName} = null");
        }
        string paramList = string.Join(", ", paramDecls);

        var sb = new StringBuilder();
        sb.Append($"public {enumName} {methodName}({paramList})\n{{\n");
        if (sig.Parameters.Count > 0)
        {
            sb.Append("    global::System.Collections.Generic.IReadOnlyDictionary<string, object?> triggerArgs = new global::System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(new global::System.Collections.Generic.Dictionary<string, object?>(global::System.StringComparer.Ordinal)\n    {\n");
            foreach (TriggerParameter param in sig.Parameters)
            {
                sb.Append($"        [{NamingHelpers.EscapeStringLiteral(param.RawName)}] = {param.CsName},\n");
            }
            sb.Append("    });\n");
        }
        else
        {
            sb.Append("    global::System.Collections.Generic.IReadOnlyDictionary<string, object?> triggerArgs = EmptyTriggerArguments;\n");
        }
        sb.Append("    var previousArgs = CurrentTriggerArguments;\n");
        sb.Append("    CurrentTriggerArguments = triggerArgs;\n");
        sb.Append("    try\n    {\n");
        sb.Append($"        var previous = {statePropName};\n");

        if (sig.IsMultiTarget)
        {
            sb.Append($"        switch (({statePropName}, target))\n        {{\n");
            foreach (TransitionDecl row in rows)
            {
                string src = modelNames.StateMembers[row.Source];
                string dst = modelNames.StateMembers[row.Target];
                sb.Append($"            case ({enumName}.{src}, {enumName}.{dst}):\n");
                AppendTransitionBody(sb, domainNames, modelNames, row);
            }
            sb.Append("            default:\n");
            sb.Append($"                throw new global::System.InvalidOperationException($\"Cannot '{trigger}' from state '{{{statePropName}}}' to '{{target}}'.\");\n");
            sb.Append("        }\n");
        }
        else
        {
            sb.Append($"        switch ({statePropName})\n        {{\n");
            foreach (TransitionDecl row in rows)
            {
                string src = modelNames.StateMembers[row.Source];
                sb.Append($"            case {enumName}.{src}:\n");
                AppendTransitionBody(sb, domainNames, modelNames, row);
            }
            sb.Append("            default:\n");
            sb.Append($"                throw new global::System.InvalidOperationException($\"Cannot '{trigger}' from state '{{{statePropName}}}'.\");\n");
            sb.Append("        }\n");
        }

        sb.Append("    }\n    finally\n    {\n        CurrentTriggerArguments = previousArgs;\n    }\n}");

        return ParseMemberDeclaration(sb.ToString())!;
    }

    private static void AppendTransitionBody(
        StringBuilder sb,
        DomainNameMap domainNames,
        ModelNameMap modelNames,
        TransitionDecl row)
    {
        string enumName = modelNames.EnumName;
        string statePropName = modelNames.StatePropertyName;
        string dst = modelNames.StateMembers[row.Target];
        string triggerLit = NamingHelpers.EscapeStringLiteral(row.Trigger);
        string modelLit = NamingHelpers.EscapeStringLiteral(NamingHelpers.StripLeadingAt(modelNames.ClassName));

        if (!string.IsNullOrWhiteSpace(row.Condition))
        {
            string guardKey = row.Condition!.Trim();
            GuardSymbolNames g = modelNames.Guards[guardKey];
            sb.Append($"                if (!{g.EvaluatorName}(triggerArgs))\n                {{\n");
            if (row.ElseTarget is not null)
            {
                string elseMember = modelNames.StateMembers[row.ElseTarget];
                sb.Append($"                {statePropName} = {enumName}.{elseMember};\n");
                sb.Append($"                OnTransitioned({triggerLit}, previous, {statePropName});\n");
                sb.Append($"                return {statePropName};\n");
            }
            else
            {
                string condLit = NamingHelpers.EscapeStringLiteral(guardKey);
                sb.Append($"                throw new global::System.InvalidOperationException($\"Guard {{{condLit}}} refused trigger {{{triggerLit}}} from state '{{previous}}'.\");\n");
            }
            sb.Append("            }\n");
        }

        sb.Append($"            {statePropName} = {enumName}.{dst};\n");
        foreach (NameRef ev in row.Emits)
        {
            string evName = domainNames.EventNames[ev.Name];
            sb.Append($"            _emittedEvents.Add(new {evName}({modelLit}, previous.ToString(), {statePropName}.ToString(), {triggerLit}));\n");
        }
        foreach (NameRef act in row.Actions)
        {
            ActionSymbolNames a = modelNames.Actions[act.Name];
            sb.Append($"            {a.InvokerName}();\n");
        }
        sb.Append($"            OnTransitioned({triggerLit}, previous, {statePropName});\n");
        sb.Append($"            return {statePropName};\n");
    }

    private static GeneratedArtifact EmitDomainEventsFile(
        DomainDecl domain,
        string domainFilePrefix,
        SymbolScope fileScope,
        List<string> eventCsNames,
        string ns,
        string sourcePath)
    {
        var members = eventCsNames
            .Select(ev => ParseMemberDeclaration(
                $"public sealed record {ev}(string Model, string FromState, string ToState, string Trigger);")!)
            .ToList();

        string content = FormatCompilationUnit(
            ns,
            Array.Empty<string>(),
            members,
            $"// <auto-generated/> Events derived from {sourcePath} (domain {domain.Name}) — do not edit.");

        string fileName = fileScope.ReserveFileName($"{domainFilePrefix}.Events", ".g.cs");
        return new GeneratedArtifact(fileName, content);
    }

    private static GeneratedArtifact EmitServiceCatalogFile(
        DomainDecl domain,
        string domainFilePrefix,
        SymbolScope fileScope,
        ServiceDecl service,
        ServiceNameMap svcNames,
        string ns,
        string sourcePath)
    {
        var sb = new StringBuilder();
        sb.Append($$"""
            public enum {{svcNames.StatusEnumName}}
            {
                Ready,
                InProgress,
                NotBuilt
            }

            public sealed record {{svcNames.DescriptorName}}(
                string Name,
                {{svcNames.StatusEnumName}} Status,
                string? Reason,
                bool ReturnsMany);

            public sealed class {{svcNames.NotBuiltExceptionName}} : global::System.InvalidOperationException
            {
                public string OperationName { get; }
                public string Reason { get; }

                public {{svcNames.NotBuiltExceptionName}}(string operationName, string reason)
                    : base($"Operation '{operationName}' is declared and not built: {reason}")
                {
                    OperationName = operationName;
                    Reason = reason;
                }
            }

            public sealed class {{svcNames.UnknownOperationExceptionName}} : global::System.InvalidOperationException
            {
                public string OperationName { get; }

                public {{svcNames.UnknownOperationExceptionName}}(string operationName)
                    : base($"Operation '{operationName}' is not declared in service '{{service.Name}}'.")
                {
                    OperationName = operationName;
                }
            }

            public static class {{svcNames.CatalogClassName}}
            {
                public static global::System.Collections.Generic.IReadOnlyList<{{svcNames.DescriptorName}}> Operations { get; } = new {{svcNames.DescriptorName}}[]
                {
            """);

        foreach (OperationDecl op in service.Operations)
        {
            string statusEnum = op.Status switch
            {
                OperationStatus.InProgress => $"{svcNames.StatusEnumName}.InProgress",
                OperationStatus.NotBuilt => $"{svcNames.StatusEnumName}.NotBuilt",
                _ => $"{svcNames.StatusEnumName}.Ready"
            };
            string reasonLit = op.Reason is null ? "null" : NamingHelpers.EscapeStringLiteral(op.Reason);
            string retMany = (op.Returns?.IsMany ?? false) ? "true" : "false";
            sb.Append($"\n        new {svcNames.DescriptorName}({NamingHelpers.EscapeStringLiteral(op.Name)}, {statusEnum}, {reasonLit}, {retMany}),");
        }

        sb.Append($$"""

                };

                public static {{svcNames.DescriptorName}} EnsureBuilt(string operationName)
                {
                    foreach (var op in Operations)
                    {
                        if (string.Equals(op.Name, operationName, global::System.StringComparison.Ordinal))
                        {
                            if (op.Status == {{svcNames.StatusEnumName}}.NotBuilt)
                            {
                                throw new {{svcNames.NotBuiltExceptionName}}(op.Name, op.Reason ?? "(no reason)");
                            }
                            return op;
                        }
                    }
                    throw new {{svcNames.UnknownOperationExceptionName}}(operationName);
                }
            }
            """);

        var parsedTree = CSharpSyntaxTree.ParseText(sb.ToString());
        var members = parsedTree.GetCompilationUnitRoot().Members.ToList();

        string content = FormatCompilationUnit(
            ns,
            Array.Empty<string>(),
            members,
            $"// <auto-generated/> Service catalog derived from {sourcePath} (domain {domain.Name}, service {service.Name}) — do not edit.");

        string fileName = fileScope.ReserveFileName($"{domainFilePrefix}.{svcNames.ServiceStem}.Catalog", ".g.cs");
        return new GeneratedArtifact(fileName, content);
    }

    private static GeneratedArtifact EmitDomainWiringsFile(
        DomainDecl domain,
        string domainFilePrefix,
        SymbolScope fileScope,
        DomainNameMap domainNames,
        string ns,
        string sourcePath)
    {
        string descriptor = domainNames.WiringDescriptorName!;
        string wiringsClass = domainNames.WiringsClassName!;
        var sb = new StringBuilder();
        sb.Append($$"""
            public sealed record {{descriptor}}(
                string Name,
                string FromService,
                string FromOperation,
                string FromField,
                string ToService,
                string ToOperation,
                string ToField);

            public static class {{wiringsClass}}
            {
                public static global::System.Collections.Generic.IReadOnlyList<{{descriptor}}> All { get; } = new {{descriptor}}[]
                {
            """);

        foreach (WiringDecl w in domain.Wirings)
        {
            sb.Append($"\n        new {descriptor}(");
            sb.Append($"{NamingHelpers.EscapeStringLiteral(w.Name)}, ");
            sb.Append($"{NamingHelpers.EscapeStringLiteral(w.From.ServiceName)}, ");
            sb.Append($"{NamingHelpers.EscapeStringLiteral(w.From.OperationName)}, ");
            sb.Append($"{NamingHelpers.EscapeStringLiteral(w.From.FieldName)}, ");
            sb.Append($"{NamingHelpers.EscapeStringLiteral(w.To.ServiceName)}, ");
            sb.Append($"{NamingHelpers.EscapeStringLiteral(w.To.OperationName)}, ");
            sb.Append($"{NamingHelpers.EscapeStringLiteral(w.To.FieldName)}),");
        }

        sb.Append("\n    };\n}");

        var parsedTree = CSharpSyntaxTree.ParseText(sb.ToString());
        var members = parsedTree.GetCompilationUnitRoot().Members.ToList();

        string content = FormatCompilationUnit(
            ns,
            Array.Empty<string>(),
            members,
            $"// <auto-generated/> Wirings derived from {sourcePath} (domain {domain.Name}) — do not edit.");

        string fileName = fileScope.ReserveFileName($"{domainFilePrefix}.Wirings", ".g.cs");
        return new GeneratedArtifact(fileName, content);
    }

    internal static string FormatCompilationUnit(
        string namespaceName,
        IEnumerable<string> usings,
        IEnumerable<MemberDeclarationSyntax> members,
        string headerComment)
    {
        FileScopedNamespaceDeclarationSyntax ns = FileScopedNamespaceDeclaration(ParseName(namespaceName))
            .WithLeadingTrivia(
                Comment(headerComment),
                LineFeed,
                Trivia(NullableDirectiveTrivia(Token(SyntaxKind.EnableKeyword), isActive: true)),
                LineFeed);

        foreach (string u in usings)
        {
            ns = ns.AddUsings(UsingDirective(ParseName(u)));
        }

        ns = ns.AddMembers(members.ToArray());

        CompilationUnitSyntax unit = CompilationUnit()
            .AddMembers(ns)
            .NormalizeWhitespace(eol: "\n");

        return unit.ToFullString() + "\n";
    }
}
