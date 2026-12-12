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
/// Emits deterministic, pure-LF C# 13 source files from a validated Kernel DSL v1.3
/// <see cref="KernelDocument"/> using Roslyn <c>SyntaxFactory</c> and <c>NormalizeWhitespace(eol: "\n")</c>.
/// </summary>
public static class CSharpCodeEmitter
{
    public static IReadOnlyList<GeneratedArtifact> Emit(KernelDocument document, EmitOptions? options = null)
    {
        var artifacts = new List<GeneratedArtifact>();

        foreach (DomainDecl domain in document.Domains)
        {
            string ns = NamingHelpers.ResolveDomainNamespace(domain, options);
            var emittedEventNames = new HashSet<string>(StringComparer.Ordinal);
            var domainEvents = new List<(string EventName, string EnumName)>();

            foreach (LevelDecl level in domain.Levels)
            {
                foreach (ModelDecl model in level.Models)
                {
                    if (model.States is null || model.States.States.IsEmpty)
                    {
                        continue;
                    }

                    string enumName = NamingHelpers.ResolveStateEnumName(model);
                    artifacts.Add(EmitStateEnumFile(domain, model, enumName, ns, document.FilePath));

                    var expanded = KernelDslExpander.ExpandTransitions(model);
                    foreach (TransitionDecl t in expanded)
                    {
                        foreach (NameRef ev in t.Emits)
                        {
                            string evName = NamingHelpers.ToPascalCase(ev.Name);
                            if (emittedEventNames.Add(evName))
                            {
                                domainEvents.Add((evName, enumName));
                            }
                        }
                    }

                    artifacts.Add(EmitModelFile(domain, model, enumName, expanded, ns, document.FilePath));
                }

                foreach (ServiceDecl service in level.Services)
                {
                    artifacts.Add(EmitServiceCatalogFile(domain, service, ns, document.FilePath));
                }
            }

            if (domainEvents.Count > 0)
            {
                artifacts.Add(EmitDomainEventsFile(domain, domainEvents, ns, document.FilePath));
            }

            if (!domain.Wirings.IsEmpty)
            {
                artifacts.Add(EmitDomainWiringsFile(domain, ns, document.FilePath));
            }
        }

        return artifacts;
    }

    private static GeneratedArtifact EmitStateEnumFile(
        DomainDecl domain,
        ModelDecl model,
        string enumName,
        string ns,
        string sourcePath)
    {
        var states = model.States!.States;
        var finalStates = new HashSet<string>(
            model.Finals.SelectMany(f => f.States).Select(s => s.Name),
            StringComparer.Ordinal);

        var enumMembers = states
            .Select(s => EnumMemberDeclaration(Identifier(NamingHelpers.ToPascalCase(s.Name))))
            .ToArray();

        var members = new List<MemberDeclarationSyntax>
        {
            EnumDeclaration(enumName)
                .AddModifiers(Token(SyntaxKind.PublicKeyword))
                .AddMembers(enumMembers)
        };

        bool hasWireValues = states.Any(s => s.ValueKind != StateValueKind.Unspecified);
        var extMethods = new List<MemberDeclarationSyntax>();

        // IsFinal helper
        var isFinalBody = new StringBuilder();
        isFinalBody.Append($"public static bool IsFinal(this {enumName} state) => state switch\n{{\n");
        foreach (StateDecl s in states)
        {
            string member = NamingHelpers.ToPascalCase(s.Name);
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
                string member = NamingHelpers.ToPascalCase(s.Name);
                string rhs = s.ValueKind == StateValueKind.None
                    ? "null"
                    : NamingHelpers.EscapeStringLiteral(s.LiteralValue ?? "");
                toWire.Append($"    {enumName}.{member} => {rhs},\n");
            }
            toWire.Append($"    _ => throw new ArgumentOutOfRangeException(nameof(state), state, null)\n}};");
            extMethods.Add(ParseMemberDeclaration(toWire.ToString())!);

            var tryParse = new StringBuilder();
            tryParse.Append($"public static bool TryParseWireValue(string? wireValue, out {enumName} state)\n{{\n");
            StateDecl? noneState = states.FirstOrDefault(s => s.ValueKind == StateValueKind.None);
            if (noneState is not null)
            {
                tryParse.Append($"    if (wireValue is null)\n    {{\n        state = {enumName}.{NamingHelpers.ToPascalCase(noneState.Name)};\n        return true;\n    }}\n");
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
                    string member = NamingHelpers.ToPascalCase(s.Name);
                    tryParse.Append($"        case {NamingHelpers.EscapeStringLiteral(s.LiteralValue)}:\n");
                    tryParse.Append($"            state = {enumName}.{member};\n");
                    tryParse.Append("            return true;\n");
                }
            }
            tryParse.Append("        default:\n            state = default;\n            return false;\n    }\n}");
            extMethods.Add(ParseMemberDeclaration(tryParse.ToString())!);
        }

        members.Add(ClassDeclaration($"{enumName}Extensions")
            .AddModifiers(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.StaticKeyword))
            .AddMembers(extMethods.ToArray()));

        string content = FormatCompilationUnit(
            ns,
            new[] { "System" },
            members,
            $"// <auto-generated/> Derived from {sourcePath} (domain {domain.Name}, model {model.Name}) — do not edit.");

        return new GeneratedArtifact($"{domain.Name}.{enumName}.g.cs", content);
    }

    private static GeneratedArtifact EmitModelFile(
        DomainDecl domain,
        ModelDecl model,
        string enumName,
        EquatableArray<TransitionDecl> expanded,
        string ns,
        string sourcePath)
    {
        string modelName = NamingHelpers.ToPascalCase(model.Name);
        string statePropName = NamingHelpers.ResolveStatePropertyName(model);
        string initialMember = NamingHelpers.ToPascalCase(model.EffectiveInitialState!);
        string ruleRecordName = $"{modelName}TransitionRule";

        var topMembers = new List<MemberDeclarationSyntax>
        {
            ParseMemberDeclaration(
                $"public sealed record {ruleRecordName}({enumName} From, {enumName} To, string Trigger, string? Condition, {enumName}? ElseTarget, IReadOnlyList<string> Emits, IReadOnlyList<string> Actions);")!
        };

        var classMembers = new List<MemberDeclarationSyntax>();

        // State property + uniform CurrentState alias
        classMembers.Add(ParseMemberDeclaration(
            $"public {enumName} {statePropName} {{ get; private set; }} = {enumName}.{initialMember};")!);
        if (!string.Equals(statePropName, "State", StringComparison.Ordinal))
        {
            classMembers.Add(ParseMemberDeclaration(
                $"public {enumName} CurrentState => {statePropName};")!);
        }
        else
        {
            classMembers.Add(ParseMemberDeclaration(
                $"public {enumName} CurrentState => State;")!);
        }

        // Emitted events buffer
        classMembers.Add(ParseMemberDeclaration("private readonly List<object> _emittedEvents = new();")!);
        classMembers.Add(ParseMemberDeclaration("public IReadOnlyList<object> EmittedEvents => _emittedEvents;")!);

        // Expanded transition table metadata
        var tableSb = new StringBuilder();
        tableSb.Append($"public static IReadOnlyList<{ruleRecordName}> TransitionTable {{ get; }} = new {ruleRecordName}[]\n{{\n");
        foreach (TransitionDecl t in expanded)
        {
            string fromVal = $"{enumName}.{NamingHelpers.ToPascalCase(t.Source)}";
            string toVal = $"{enumName}.{NamingHelpers.ToPascalCase(t.Target)}";
            string trigLit = NamingHelpers.EscapeStringLiteral(t.Trigger);
            string condLit = t.Condition is null ? "null" : NamingHelpers.EscapeStringLiteral(t.Condition);
            string elseLit = t.ElseTarget is null ? "null" : $"{enumName}.{NamingHelpers.ToPascalCase(t.ElseTarget)}";
            string emitsArr = t.Emits.IsEmpty
                ? "Array.Empty<string>()"
                : $"new string[] {{ {string.Join(", ", t.Emits.Select(e => NamingHelpers.EscapeStringLiteral(e.Name)))} }}";
            string actionsArr = t.Actions.IsEmpty
                ? "Array.Empty<string>()"
                : $"new string[] {{ {string.Join(", ", t.Actions.Select(a => NamingHelpers.EscapeStringLiteral(a.Name)))} }}";
            tableSb.Append($"    new {ruleRecordName}({fromVal}, {toVal}, {trigLit}, {condLit}, {elseLit}, {emitsArr}, {actionsArr}),\n");
        }
        tableSb.Append("};");
        classMembers.Add(ParseMemberDeclaration(tableSb.ToString())!);

        // AllowedTargets helper
        classMembers.Add(ParseMemberDeclaration(
            $$"""
            public IReadOnlyList<{{enumName}}> AllowedTargets(string trigger)
            {
                var results = new List<{{enumName}}>();
                foreach (var rule in TransitionTable)
                {
                    if (rule.From == {{statePropName}} && string.Equals(rule.Trigger, trigger, StringComparison.Ordinal))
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

        // Collect all named predicate guards and `do` actions across expanded transitions
        var guardPredicates = new SortedSet<string>(StringComparer.Ordinal);
        var doActions = new SortedSet<string>(StringComparer.Ordinal);
        foreach (TransitionDecl t in expanded)
        {
            if (NamingHelpers.IsSingleIdentifier(t.Condition))
            {
                guardPredicates.Add(t.Condition!.Trim());
            }
            foreach (NameRef act in t.Actions)
            {
                doActions.Add(act.Name);
            }
        }

        // Group expanded transitions by trigger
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
            bool isMultiTarget = IsMultiTargetTrigger(rows);
            classMembers.Add(BuildTriggerMethod(modelName, enumName, statePropName, trigger, rows, isMultiTarget));
        }

        // Guard delegate properties + optional partial hooks
        foreach (string pred in guardPredicates)
        {
            string predPascal = NamingHelpers.ToPascalCase(pred);
            classMembers.Add(ParseMemberDeclaration($"public Func<bool>? Guard{predPascal} {{ get; set; }}")!);
            classMembers.Add(ParseMemberDeclaration($"partial void OnCheck{predPascal}(ref bool allowed);")!);
            classMembers.Add(ParseMemberDeclaration(
                $$"""
                private bool Evaluate{{predPascal}}()
                {
                    if (Guard{{predPascal}} is not null)
                    {
                        return Guard{{predPascal}}();
                    }
                    bool allowed = true;
                    OnCheck{{predPascal}}(ref allowed);
                    return allowed;
                }
                """)!);
        }

        // Action delegate properties + optional partial hooks
        foreach (string act in doActions)
        {
            string actPascal = NamingHelpers.ToPascalCase(act);
            classMembers.Add(ParseMemberDeclaration($"public Action? Action{actPascal} {{ get; set; }}")!);
            classMembers.Add(ParseMemberDeclaration($"partial void OnDo{actPascal}();")!);
            classMembers.Add(ParseMemberDeclaration(
                $$"""
                private void Invoke{{actPascal}}()
                {
                    Action{{actPascal}}?.Invoke();
                    OnDo{{actPascal}}();
                }
                """)!);
        }

        // Partial lifecycle notification hook
        classMembers.Add(ParseMemberDeclaration(
            $"partial void OnTransitioned(string trigger, {enumName} fromState, {enumName} toState);")!);

        topMembers.Add(ClassDeclaration(modelName)
            .AddModifiers(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.SealedKeyword), Token(SyntaxKind.PartialKeyword))
            .AddMembers(classMembers.ToArray()));

        string content = FormatCompilationUnit(
            ns,
            new[] { "System", "System.Collections.Generic" },
            topMembers,
            $"// <auto-generated/> Derived from {sourcePath} (domain {domain.Name}, model {model.Name}) — do not edit.");

        return new GeneratedArtifact($"{domain.Name}.{modelName}.g.cs", content);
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
        string modelName,
        string enumName,
        string statePropName,
        string trigger,
        List<TransitionDecl> rows,
        bool isMultiTarget)
    {
        string methodName = NamingHelpers.ToPascalCase(trigger);
        var sb = new StringBuilder();

        if (isMultiTarget)
        {
            sb.Append($"public {enumName} {methodName}({enumName} target)\n{{\n");
            sb.Append($"    var previous = {statePropName};\n");
            sb.Append($"    switch (({statePropName}, target))\n    {{\n");
            var emittedCases = new HashSet<(string, string)>();
            foreach (TransitionDecl row in rows)
            {
                if (!emittedCases.Add((row.Source, row.Target)))
                {
                    continue;
                }
                string src = NamingHelpers.ToPascalCase(row.Source);
                string dst = NamingHelpers.ToPascalCase(row.Target);
                sb.Append($"        case ({enumName}.{src}, {enumName}.{dst}):\n");
                AppendTransitionBody(sb, modelName, enumName, statePropName, row);
            }
            sb.Append("        default:\n");
            sb.Append($"            throw new InvalidOperationException($\"Cannot '{trigger}' from state '{{{statePropName}}}' to '{{target}}'.\");\n");
            sb.Append("    }\n}");
        }
        else
        {
            sb.Append($"public {enumName} {methodName}()\n{{\n");
            sb.Append($"    var previous = {statePropName};\n");
            sb.Append($"    switch ({statePropName})\n    {{\n");
            foreach (TransitionDecl row in rows)
            {
                string src = NamingHelpers.ToPascalCase(row.Source);
                sb.Append($"        case {enumName}.{src}:\n");
                AppendTransitionBody(sb, modelName, enumName, statePropName, row);
            }
            sb.Append("        default:\n");
            sb.Append($"            throw new InvalidOperationException($\"Cannot '{trigger}' from state '{{{statePropName}}}'.\");\n");
            sb.Append("    }\n}");
        }

        return ParseMemberDeclaration(sb.ToString())!;
    }

    private static void AppendTransitionBody(
        StringBuilder sb,
        string modelName,
        string enumName,
        string statePropName,
        TransitionDecl row)
    {
        string dst = NamingHelpers.ToPascalCase(row.Target);
        string triggerLit = NamingHelpers.EscapeStringLiteral(row.Trigger);
        string modelLit = NamingHelpers.EscapeStringLiteral(modelName);

        if (NamingHelpers.IsSingleIdentifier(row.Condition))
        {
            string predPascal = NamingHelpers.ToPascalCase(row.Condition!.Trim());
            sb.Append($"            if (!Evaluate{predPascal}())\n            {{\n");
            if (row.ElseTarget is not null)
            {
                string elseMember = NamingHelpers.ToPascalCase(row.ElseTarget);
                sb.Append($"                {statePropName} = {enumName}.{elseMember};\n");
                sb.Append($"                OnTransitioned({triggerLit}, previous, {statePropName});\n");
                sb.Append($"                return {statePropName};\n");
            }
            else
            {
                string condLit = NamingHelpers.EscapeStringLiteral(row.Condition!.Trim());
                sb.Append($"                throw new InvalidOperationException($\"Guard {{{condLit}}} refused trigger {{{triggerLit}}} from state '{{previous}}'.\");\n");
            }
            sb.Append("            }\n");
        }

        sb.Append($"            {statePropName} = {enumName}.{dst};\n");
        foreach (NameRef ev in row.Emits)
        {
            string evName = NamingHelpers.ToPascalCase(ev.Name);
            sb.Append($"            _emittedEvents.Add(new {evName}({modelLit}, previous.ToString(), {statePropName}.ToString(), {triggerLit}));\n");
        }
        foreach (NameRef act in row.Actions)
        {
            string actPascal = NamingHelpers.ToPascalCase(act.Name);
            sb.Append($"            Invoke{actPascal}();\n");
        }
        sb.Append($"            OnTransitioned({triggerLit}, previous, {statePropName});\n");
        sb.Append($"            return {statePropName};\n");
    }

    private static GeneratedArtifact EmitDomainEventsFile(
        DomainDecl domain,
        List<(string EventName, string EnumName)> events,
        string ns,
        string sourcePath)
    {
        var members = events
            .Select(e => ParseMemberDeclaration(
                $"public sealed record {e.EventName}(string Model, string FromState, string ToState, string Trigger);")!)
            .ToList();

        string content = FormatCompilationUnit(
            ns,
            Array.Empty<string>(),
            members,
            $"// <auto-generated/> Events derived from {sourcePath} (domain {domain.Name}) — do not edit.");

        return new GeneratedArtifact($"{domain.Name}.Events.g.cs", content);
    }

    private static GeneratedArtifact EmitServiceCatalogFile(
        DomainDecl domain,
        ServiceDecl service,
        string ns,
        string sourcePath)
    {
        string serviceName = NamingHelpers.ToPascalCase(service.Name);
        var sb = new StringBuilder();
        sb.Append($$"""
            public enum {{serviceName}}OperationStatus
            {
                Ready,
                InProgress,
                NotBuilt
            }

            public sealed record {{serviceName}}OperationDescriptor(
                string Name,
                {{serviceName}}OperationStatus Status,
                string? Reason,
                bool ReturnsMany);

            public sealed class {{serviceName}}OperationNotBuiltException : InvalidOperationException
            {
                public string OperationName { get; }
                public string Reason { get; }

                public {{serviceName}}OperationNotBuiltException(string operationName, string reason)
                    : base($"Operation '{operationName}' is declared and not built: {reason}")
                {
                    OperationName = operationName;
                    Reason = reason;
                }
            }

            public sealed class {{serviceName}}UnknownOperationException : InvalidOperationException
            {
                public string OperationName { get; }

                public {{serviceName}}UnknownOperationException(string operationName)
                    : base($"Operation '{operationName}' is not declared in service '{{serviceName}}'.")
                {
                    OperationName = operationName;
                }
            }

            public static class {{serviceName}}Catalog
            {
                public static IReadOnlyList<{{serviceName}}OperationDescriptor> Operations { get; } = new {{serviceName}}OperationDescriptor[]
                {
            """);

        foreach (OperationDecl op in service.Operations)
        {
            string statusEnum = op.Status switch
            {
                OperationStatus.InProgress => $"{serviceName}OperationStatus.InProgress",
                OperationStatus.NotBuilt => $"{serviceName}OperationStatus.NotBuilt",
                _ => $"{serviceName}OperationStatus.Ready"
            };
            string reasonLit = op.Reason is null ? "null" : NamingHelpers.EscapeStringLiteral(op.Reason);
            string retMany = (op.Returns?.IsMany ?? false) ? "true" : "false";
            sb.Append($"\n        new {serviceName}OperationDescriptor({NamingHelpers.EscapeStringLiteral(op.Name)}, {statusEnum}, {reasonLit}, {retMany}),");
        }

        sb.Append($$"""

                };

                public static {{serviceName}}OperationDescriptor EnsureBuilt(string operationName)
                {
                    foreach (var op in Operations)
                    {
                        if (string.Equals(op.Name, operationName, StringComparison.Ordinal))
                        {
                            if (op.Status == {{serviceName}}OperationStatus.NotBuilt)
                            {
                                throw new {{serviceName}}OperationNotBuiltException(op.Name, op.Reason ?? "(no reason)");
                            }
                            return op;
                        }
                    }
                    throw new {{serviceName}}UnknownOperationException(operationName);
                }
            }
            """);

        var parsedTree = CSharpSyntaxTree.ParseText(sb.ToString());
        var members = parsedTree.GetCompilationUnitRoot().Members.ToList();

        string content = FormatCompilationUnit(
            ns,
            new[] { "System", "System.Collections.Generic" },
            members,
            $"// <auto-generated/> Service catalog derived from {sourcePath} (domain {domain.Name}, service {service.Name}) — do not edit.");

        return new GeneratedArtifact($"{domain.Name}.{serviceName}.Catalog.g.cs", content);
    }

    private static GeneratedArtifact EmitDomainWiringsFile(
        DomainDecl domain,
        string ns,
        string sourcePath)
    {
        string domainName = NamingHelpers.ToPascalCase(domain.Name);
        var sb = new StringBuilder();
        sb.Append($$"""
            public sealed record {{domainName}}WiringDescriptor(
                string Name,
                string FromService,
                string FromOperation,
                string FromField,
                string ToService,
                string ToOperation,
                string ToField);

            public static class {{domainName}}Wirings
            {
                public static IReadOnlyList<{{domainName}}WiringDescriptor> All { get; } = new {{domainName}}WiringDescriptor[]
                {
            """);

        foreach (WiringDecl w in domain.Wirings)
        {
            sb.Append($"\n        new {domainName}WiringDescriptor(");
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
            new[] { "System.Collections.Generic" },
            members,
            $"// <auto-generated/> Wirings derived from {sourcePath} (domain {domain.Name}) — do not edit.");

        return new GeneratedArtifact($"{domain.Name}.Wirings.g.cs", content);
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
