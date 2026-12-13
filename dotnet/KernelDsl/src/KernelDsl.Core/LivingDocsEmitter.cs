using System.Text;

#if KERNEL_DSL_EMBEDDED
namespace Everapp.KernelDsl.Embedded;
#else
namespace Everapp.KernelDsl;
#endif

/// <summary>
/// Derives deterministic, pure-LF Markdown summaries and Mermaid <c>stateDiagram-v2</c>
/// diagrams from Kernel DSL v1.3 models per <c>KERNEL_DSL.md</c> §5.3 &amp; §5.4.
/// </summary>
public static class LivingDocsEmitter
{
    public static IReadOnlyList<GeneratedArtifact> Emit(KernelDocument document) =>
        Emit(new[] { document });

    public static IReadOnlyList<GeneratedArtifact> Emit(IReadOnlyList<KernelDocument> documents)
    {
        var artifacts = new List<GeneratedArtifact>();
        var fileScope = new SymbolScope();
        CompilationNameMap compNames = CompilationNameMap.Build(documents, options: null);

        for (int docIdx = 0; docIdx < documents.Count; docIdx++)
        {
            KernelDocument document = documents[docIdx];
            for (int domIdx = 0; domIdx < document.Domains.Count; domIdx++)
            {
                DomainDecl domain = document.Domains[domIdx];
                DomainNameMap domainNames = compNames.ForDomain(docIdx, domIdx);
                string fileStem = NamingHelpers.StripLeadingAt(domainNames.DomainName);
                string fileName = fileScope.ReserveFileName(fileStem, ".md");
                artifacts.Add(EmitDomainDoc(domain, fileName, document.FilePath));
            }
        }
        return artifacts;
    }

    private static GeneratedArtifact EmitDomainDoc(DomainDecl domain, string fileName, string sourcePath)
    {
        var sb = new StringBuilder();
        sb.Append($"<!-- GENERATED from {sourcePath} by KernelDsl LivingDocsEmitter. Do not edit. -->\n\n");
        sb.Append($"# Domain `{domain.Name}`\n\n");
        if (!string.IsNullOrWhiteSpace(domain.Description))
        {
            sb.Append(domain.Description).Append("\n\n");
        }

        var notBuiltOps = new List<(string Service, OperationDecl Op)>();

        foreach (LevelDecl level in domain.Levels)
        {
            sb.Append($"## Level `{level.Name}`\n\n");

            foreach (ModelDecl model in level.Models)
            {
                AppendModelSection(sb, model);
            }

            foreach (ServiceDecl service in level.Services)
            {
                AppendServiceSection(sb, service);
                foreach (OperationDecl op in service.Operations)
                {
                    if (op.Status == OperationStatus.NotBuilt)
                    {
                        notBuiltOps.Add((service.Name, op));
                    }
                }
            }
        }

        if (notBuiltOps.Count > 0)
        {
            sb.Append("## Declared and Not Built\n\n");
            foreach (var (service, op) in notBuiltOps)
            {
                sb.Append($"- `{service}.{op.Name}` — {op.Reason ?? "(no reason)"}\n");
            }
            sb.Append('\n');
        }

        if (!domain.Wirings.IsEmpty)
        {
            sb.Append("## Wirings\n\n");
            sb.Append("| Wiring | From | To | Description |\n|---|---|---|---|\n");
            foreach (WiringDecl w in domain.Wirings)
            {
                sb.Append($"| `{w.Name}` | `{w.From.ServiceName}.{w.From.OperationName}.{w.From.FieldName}` | `{w.To.ServiceName}.{w.To.OperationName}.{w.To.FieldName}` | {w.Description ?? ""} |\n");
            }
            sb.Append('\n');
        }

        if (!domain.Constraints.IsEmpty)
        {
            sb.Append("## Architectural Constraints\n\n");
            foreach (ConstraintDecl c in domain.Constraints)
            {
                string verb = c.Kind == ConstraintKind.Forbid ? "forbid" : "allow";
                string targetKind = c.TargetKind == ConstraintTargetKind.Package ? "package" : "domain";
                sb.Append($"- `{verb} imports from {targetKind} {c.Target}`\n");
            }
            sb.Append('\n');
        }

        return new GeneratedArtifact(fileName, sb.ToString());
    }

    private static void AppendModelSection(StringBuilder sb, ModelDecl model)
    {
        sb.Append($"### Model `{model.Name}`\n\n");
        if (!string.IsNullOrWhiteSpace(model.Description))
        {
            sb.Append(model.Description).Append("\n\n");
        }

        if (!model.Fields.IsEmpty)
        {
            sb.Append("| Field | Type |\n|---|---|\n");
            foreach (FieldDecl field in model.Fields)
            {
                sb.Append($"| `{field.Name}` | `{field.TypeText}` |\n");
            }
            sb.Append('\n');
        }

        if (model.States is not null && !model.States.States.IsEmpty)
        {
            EquatableArray<TransitionDecl> expanded = KernelDslExpander.ExpandTransitions(model);
            var finalStates = new HashSet<string>(
                model.Finals.SelectMany(f => f.States).Select(s => s.Name),
                StringComparer.Ordinal);

            sb.Append("```mermaid\nstateDiagram-v2\n");
            foreach (StateDecl state in model.States.States)
            {
                if (state.ValueKind == StateValueKind.None)
                {
                    sb.Append($"    {state.Name} : {state.Name} (none)\n");
                }
                else if (state.ValueKind == StateValueKind.Literal && state.LiteralValue is not null)
                {
                    sb.Append($"    {state.Name} : {state.Name} (\"{state.LiteralValue}\")\n");
                }
            }

            if (model.EffectiveInitialState is not null)
            {
                sb.Append($"    [*] --> {model.EffectiveInitialState}\n");
            }

            foreach (TransitionDecl t in expanded)
            {
                string label = t.Condition is not null
                    ? $"{t.Trigger} [if {t.Condition}]"
                    : t.Trigger;
                sb.Append($"    {t.Source} --> {t.Target} : {label}\n");
                if (t.ElseTarget is not null)
                {
                    sb.Append($"    {t.Source} --> {t.ElseTarget} : {t.Trigger} [else]\n");
                }
            }

            foreach (StateDecl state in model.States.States)
            {
                if (finalStates.Contains(state.Name))
                {
                    sb.Append($"    {state.Name} --> [*]\n");
                }
            }
            sb.Append("```\n\n");
        }

        if (!model.Invariants.IsEmpty)
        {
            sb.Append("**Invariants:**\n\n");
            foreach (InvariantDecl inv in model.Invariants)
            {
                sb.Append($"- {inv.Text}\n");
            }
            sb.Append('\n');
        }
    }

    private static void AppendServiceSection(StringBuilder sb, ServiceDecl service)
    {
        sb.Append($"### Service `{service.Name}`\n\n");
        if (!string.IsNullOrWhiteSpace(service.Description))
        {
            sb.Append(service.Description).Append("\n\n");
        }

        if (!service.Operations.IsEmpty)
        {
            sb.Append("| Operation | Status | Parameters | Returns |\n|---|---|---|---|\n");
            foreach (OperationDecl op in service.Operations)
            {
                string status = op.Status switch
                {
                    OperationStatus.InProgress => "in-progress",
                    OperationStatus.NotBuilt => "not-built",
                    _ => "ready"
                };
                string parms = op.Parameters.IsEmpty
                    ? "—"
                    : string.Join(", ", op.Parameters.Select(p => p.TypeText is null ? $"`{p.Name}`" : $"`{p.Name}: {p.TypeText}`"));
                string rets = op.Returns is null
                    ? "—"
                    : (op.Returns.IsMany ? "many " : "") + string.Join(", ", op.Returns.Fields.Select(f => f.TypeText is null ? $"`{f.Name}`" : $"`{f.Name}: {f.TypeText}`"));
                sb.Append($"| `{op.Name}` | **{status}** | {parms} | {rets} |\n");
            }
            sb.Append('\n');
        }
    }
}
