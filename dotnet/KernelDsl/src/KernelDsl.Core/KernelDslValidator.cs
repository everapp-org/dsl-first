using System.Collections.Immutable;

#if KERNEL_DSL_EMBEDDED
namespace Everapp.KernelDsl.Embedded;
#else
namespace Everapp.KernelDsl;
#endif

/// <summary>
/// Validates all Kernel DSL v1.1, v1.2, and v1.3 well-formedness rules from
/// <c>dsl_first_methodology/KERNEL_DSL.md</c> §6, emitting structured diagnostics with exact source spans.
/// </summary>
public static class KernelDslValidator
{
    public static EquatableArray<KernelDiagnostic> Validate(KernelDocument document)
    {
        var diagnostics = ImmutableArray.CreateBuilder<KernelDiagnostic>();

        foreach (DomainDecl domain in document.Domains)
        {
            ValidateDomain(domain, diagnostics);
        }

        return new EquatableArray<KernelDiagnostic>(diagnostics.ToImmutable());
    }

    private static void ValidateDomain(DomainDecl domain, ImmutableArray<KernelDiagnostic>.Builder diagnostics)
    {
        var allServices = new List<ServiceDecl>();
        foreach (LevelDecl level in domain.Levels)
        {
            foreach (ModelDecl model in level.Models)
            {
                ValidateModel(model, diagnostics);
            }
            foreach (ServiceDecl service in level.Services)
            {
                allServices.Add(service);
                ValidateService(service, diagnostics);
            }
        }

        ValidateWirings(domain, allServices, diagnostics);
    }

    private static void ValidateModel(ModelDecl model, ImmutableArray<KernelDiagnostic>.Builder diagnostics)
    {
        var fieldsByName = new Dictionary<string, FieldDecl>(StringComparer.Ordinal);
        foreach (FieldDecl field in model.Fields)
        {
            fieldsByName[field.Name] = field;
        }

        var declaredStates = new HashSet<string>(StringComparer.Ordinal);
        bool hasAnyValue = false;
        bool hasAnyWithoutValue = false;
        int noneCount = 0;
        var seenWireValues = new HashSet<string>(StringComparer.Ordinal);

        if (model.States is not null)
        {
            foreach (StateDecl state in model.States.States)
            {
                if (!declaredStates.Add(state.Name))
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.DuplicateState,
                        $"Model '{model.Name}' declares duplicate state '{state.Name}'.",
                        state.NameSpan));
                }

                if (state.ValueKind == StateValueKind.Unspecified)
                {
                    hasAnyWithoutValue = true;
                }
                else
                {
                    hasAnyValue = true;
                    if (state.ValueKind == StateValueKind.None)
                    {
                        noneCount++;
                        if (noneCount > 1)
                        {
                            diagnostics.Add(Error(
                                DiagnosticIds.MultipleNoneStates,
                                $"Model '{model.Name}' declares more than one state with value 'none' (at '{state.Name}').",
                                state.ValueSpan ?? state.Span));
                        }
                    }
                    else if (state.LiteralValue is not null && !seenWireValues.Add(state.LiteralValue))
                    {
                        diagnostics.Add(Error(
                            DiagnosticIds.DuplicateStateValue,
                            $"Model '{model.Name}' assigns duplicate wire value \"{state.LiteralValue}\" to state '{state.Name}'.",
                            state.ValueSpan ?? state.Span));
                    }
                }
            }

            if (hasAnyValue && hasAnyWithoutValue)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.PartialStateValues,
                    $"Model '{model.Name}' mixes states with values and states without values; if one state has a value, every state must have a value.",
                    model.States.Span));
            }

            if (model.States.StateFieldName is not null)
            {
                if (!fieldsByName.TryGetValue(model.States.StateFieldName, out FieldDecl? stateField))
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.UndeclaredStateField,
                        $"Model '{model.Name}' declares 'states in {model.States.StateFieldName}', which is not a declared field of the model.",
                        model.States.StateFieldSpan ?? model.States.Span));
                }
                else if (noneCount > 0 && !IsOptionalType(stateField.TypeText))
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.NoneRequiresOptionalStateField,
                        $"Model '{model.Name}' has a state with value 'none', so field '{stateField.Name}' (type '{stateField.TypeText}') must be optional (e.g. '{stateField.TypeText}?' or 'Optional<{stateField.TypeText}>').",
                        stateField.TypeSpan));
                }
            }
        }

        // Initial & final declarations (v1.3 §6)
        if (model.Initials.Count > 1)
        {
            for (int i = 1; i < model.Initials.Count; i++)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.DuplicateInitial,
                    $"Model '{model.Name}' has more than one 'initial' declaration.",
                    model.Initials[i].Span));
            }
        }

        if (model.Finals.Count > 1)
        {
            for (int i = 1; i < model.Finals.Count; i++)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.DuplicateFinal,
                    $"Model '{model.Name}' has more than one 'final' declaration.",
                    model.Finals[i].Span));
            }
        }

        foreach (InitialDecl init in model.Initials)
        {
            if (!declaredStates.Contains(init.StateName))
            {
                diagnostics.Add(Error(
                    DiagnosticIds.UndeclaredInitialOrFinalState,
                    $"Model '{model.Name}' declares initial state '{init.StateName}', which is not in 'states'.",
                    init.StateSpan));
            }
        }

        var finalStates = new HashSet<string>(StringComparer.Ordinal);
        foreach (FinalDecl fin in model.Finals)
        {
            foreach (NameRef s in fin.States)
            {
                if (!declaredStates.Contains(s.Name))
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.UndeclaredInitialOrFinalState,
                        $"Model '{model.Name}' declares final state '{s.Name}', which is not in 'states'.",
                        s.Span));
                }
                else
                {
                    finalStates.Add(s.Name);
                }
            }
        }

        string? effectiveInitial = model.EffectiveInitialState;
        if (effectiveInitial is not null && finalStates.Contains(effectiveInitial))
        {
            SourceSpan span = model.Initials.Count > 0 ? model.Initials[0].StateSpan : model.States!.States[0].NameSpan;
            diagnostics.Add(Error(
                DiagnosticIds.InitialStateIsFinal,
                $"Model '{model.Name}' initial state '{effectiveInitial}' cannot also be declared 'final'.",
                span));
        }

        // Wildcard source requires `states`
        if (model.States is null)
        {
            foreach (TransitionDecl t in model.Transitions)
            {
                if (t.IsWildcard)
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.WildcardWithoutStates,
                        $"Model '{model.Name}' uses wildcard transition source '*' without declaring a 'states' block.",
                        t.SourceSpan));
                }
            }
        }

        // Detect duplicate declared transitions that share the same (source, target, trigger) key
        // (two named rows or two wildcard rows for the same target & trigger).
        var seenDeclaredTransitions = new HashSet<(bool IsWildcard, string Source, string Target, string Trigger)>();
        foreach (TransitionDecl t in model.Transitions)
        {
            var key = (t.IsWildcard, t.Source, t.Target, t.Trigger);
            if (!seenDeclaredTransitions.Add(key))
            {
                diagnostics.Add(Error(
                    DiagnosticIds.DuplicateTransition,
                    $"Model '{model.Name}' declares duplicate transition '{t.Source} -> {t.Target} on {t.Trigger}'.",
                    t.Span));
            }
        }

        // Expand `*` transitions and validate post-expansion rules
        EquatableArray<TransitionDecl> expanded = KernelDslExpander.ExpandTransitions(model);
        foreach (TransitionDecl t in expanded)
        {
            if (model.States is not null)
            {
                if (!declaredStates.Contains(t.Source))
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.UndeclaredState,
                        $"Transition '{t.Trigger}' in model '{model.Name}' references undeclared source state '{t.Source}'.",
                        t.SourceSpan));
                }
                if (!declaredStates.Contains(t.Target))
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.UndeclaredState,
                        $"Transition '{t.Trigger}' in model '{model.Name}' references undeclared target state '{t.Target}'.",
                        t.TargetSpan));
                }
                if (t.ElseTarget is not null && !declaredStates.Contains(t.ElseTarget))
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.UndeclaredElseState,
                        $"Transition '{t.Trigger}' in model '{model.Name}' references undeclared 'else' target state '{t.ElseTarget}'.",
                        t.ElseTargetSpan ?? t.Span));
                }
            }

            if (finalStates.Contains(t.Source))
            {
                diagnostics.Add(Error(
                    DiagnosticIds.TransitionFromFinalState,
                    $"Transition '{t.Trigger}' in model '{model.Name}' emanates from final state '{t.Source}'.",
                    t.SourceSpan));
            }
        }

        // Reachability check applies ONLY when `initial` is explicitly declared (KERNEL_DSL.md §6 & §7.2).
        if (model.HasExplicitInitial
            && model.States is not null
            && effectiveInitial is not null
            && declaredStates.Contains(effectiveInitial))
        {
            var adjacency = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (TransitionDecl t in expanded)
            {
                if (!adjacency.TryGetValue(t.Source, out List<string>? next))
                {
                    next = new List<string>();
                    adjacency[t.Source] = next;
                }
                next.Add(t.Target);
                if (t.ElseTarget is not null)
                {
                    next.Add(t.ElseTarget);
                }
            }

            var visited = new HashSet<string>(StringComparer.Ordinal) { effectiveInitial };
            var queue = new Queue<string>();
            queue.Enqueue(effectiveInitial);
            while (queue.Count > 0)
            {
                string current = queue.Dequeue();
                if (adjacency.TryGetValue(current, out List<string>? targets))
                {
                    foreach (string target in targets)
                    {
                        if (declaredStates.Contains(target) && visited.Add(target))
                        {
                            queue.Enqueue(target);
                        }
                    }
                }
            }

            foreach (StateDecl state in model.States.States)
            {
                if (!visited.Contains(state.Name))
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.UnreachableState,
                        $"State '{state.Name}' in model '{model.Name}' is not reachable from initial state '{effectiveInitial}'.",
                        state.NameSpan));
                }
            }
        }
    }

    private static void ValidateService(ServiceDecl service, ImmutableArray<KernelDiagnostic>.Builder diagnostics)
    {
        foreach (OperationDecl op in service.Operations)
        {
            if (op.Status == OperationStatus.NotBuilt)
            {
                if (string.IsNullOrWhiteSpace(op.Reason))
                {
                    diagnostics.Add(Error(
                        DiagnosticIds.NotBuiltMissingReason,
                        $"Operation '{service.Name}.{op.Name}' has status 'not-built' and must declare a non-empty 'reason'.",
                        op.StatusSpan ?? op.Span));
                }
            }
            else if (op.Reason is not null)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.BuiltOperationHasReason,
                    $"Operation '{service.Name}.{op.Name}' has built status '{op.Status}' and must not declare a 'reason'.",
                    op.ReasonSpan ?? op.Span));
            }
        }
    }

    private static void ValidateWirings(
        DomainDecl domain,
        List<ServiceDecl> services,
        ImmutableArray<KernelDiagnostic>.Builder diagnostics)
    {
        var seenWiringNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (WiringDecl wiring in domain.Wirings)
        {
            if (!seenWiringNames.Add(wiring.Name))
            {
                diagnostics.Add(Error(
                    DiagnosticIds.DuplicateWiringName,
                    $"Domain '{domain.Name}' declares duplicate wiring name '{wiring.Name}'.",
                    wiring.NameSpan));
            }

            List<OperationDecl> fromMatches = ResolveOperations(services, wiring.From);
            OperationDecl? fromOp = null;
            if (fromMatches.Count == 0)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.UnresolvedWiringEndpoint,
                    $"Wiring '{wiring.Name}' 'from' endpoint '{wiring.From.ServiceName}.{wiring.From.OperationName}' does not resolve to an operation in domain '{domain.Name}'.",
                    wiring.From.Span));
            }
            else if (fromMatches.Count > 1)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.UnresolvedWiringEndpoint,
                    $"Wiring '{wiring.Name}' 'from' endpoint '{wiring.From.ServiceName}.{wiring.From.OperationName}' is ambiguous: resolves to {fromMatches.Count} operations in domain '{domain.Name}', expected exactly one.",
                    wiring.From.Span));
            }
            else
            {
                fromOp = fromMatches[0];
            }

            List<OperationDecl> toMatches = ResolveOperations(services, wiring.To);
            OperationDecl? toOp = null;
            if (toMatches.Count == 0)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.UnresolvedWiringEndpoint,
                    $"Wiring '{wiring.Name}' 'to' endpoint '{wiring.To.ServiceName}.{wiring.To.OperationName}' does not resolve to an operation in domain '{domain.Name}'.",
                    wiring.To.Span));
            }
            else if (toMatches.Count > 1)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.UnresolvedWiringEndpoint,
                    $"Wiring '{wiring.Name}' 'to' endpoint '{wiring.To.ServiceName}.{wiring.To.OperationName}' is ambiguous: resolves to {toMatches.Count} operations in domain '{domain.Name}', expected exactly one.",
                    wiring.To.Span));
            }
            else
            {
                toOp = toMatches[0];
            }

            if (fromOp is null || toOp is null)
            {
                continue;
            }

            List<TypedParamDecl> fromFields = fromOp.Returns is null
                ? new List<TypedParamDecl>()
                : fromOp.Returns.Fields.Where(f => f.Name == wiring.From.FieldName).ToList();
            TypedParamDecl? fromField = null;
            if (fromFields.Count == 0)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.MissingWiringField,
                    $"Wiring '{wiring.Name}': source operation '{wiring.From.ServiceName}.{wiring.From.OperationName}' does not declare return field '{wiring.From.FieldName}'.",
                    wiring.From.Span));
            }
            else if (fromFields.Count > 1)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.MissingWiringField,
                    $"Wiring '{wiring.Name}': source operation '{wiring.From.ServiceName}.{wiring.From.OperationName}' declares return field '{wiring.From.FieldName}' {fromFields.Count} times, expected exactly once.",
                    wiring.From.Span));
            }
            else
            {
                fromField = fromFields[0];
            }

            List<TypedParamDecl> toParams = toOp.Parameters.Where(p => p.Name == wiring.To.FieldName).ToList();
            TypedParamDecl? toParam = null;
            if (toParams.Count == 0)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.MissingWiringField,
                    $"Wiring '{wiring.Name}': target operation '{wiring.To.ServiceName}.{wiring.To.OperationName}' does not declare parameter '{wiring.To.FieldName}'.",
                    wiring.To.Span));
            }
            else if (toParams.Count > 1)
            {
                diagnostics.Add(Error(
                    DiagnosticIds.MissingWiringField,
                    $"Wiring '{wiring.Name}': target operation '{wiring.To.ServiceName}.{wiring.To.OperationName}' declares parameter '{wiring.To.FieldName}' {toParams.Count} times, expected exactly once.",
                    wiring.To.Span));
            }
            else
            {
                toParam = toParams[0];
            }

            if (fromField is null || toParam is null)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(fromField.TypeText) || string.IsNullOrWhiteSpace(toParam.TypeText))
            {
                diagnostics.Add(Error(
                    DiagnosticIds.WiringTypeMismatch,
                    $"Wiring '{wiring.Name}': both '{wiring.From.ServiceName}.{wiring.From.OperationName}.{wiring.From.FieldName}' and '{wiring.To.ServiceName}.{wiring.To.OperationName}.{wiring.To.FieldName}' must declare a type.",
                    wiring.Span));
            }
            else if (!string.Equals(fromField.TypeText, toParam.TypeText, StringComparison.Ordinal))
            {
                diagnostics.Add(Error(
                    DiagnosticIds.WiringTypeMismatch,
                    $"Wiring '{wiring.Name}': '{wiring.From.ServiceName}.{wiring.From.OperationName}.{wiring.From.FieldName}' has type '{fromField.TypeText}', but '{wiring.To.ServiceName}.{wiring.To.OperationName}.{wiring.To.FieldName}' expects '{toParam.TypeText}'.",
                    wiring.Span));
            }
        }
    }

    private static List<OperationDecl> ResolveOperations(List<ServiceDecl> services, EndpointRef endpoint)
    {
        var matches = new List<OperationDecl>();
        foreach (ServiceDecl service in services)
        {
            if (!string.Equals(service.Name, endpoint.ServiceName, StringComparison.Ordinal))
            {
                continue;
            }
            foreach (OperationDecl op in service.Operations)
            {
                if (string.Equals(op.Name, endpoint.OperationName, StringComparison.Ordinal))
                {
                    matches.Add(op);
                }
            }
        }
        return matches;
    }

    internal static bool IsOptionalType(string typeText)
    {
        string trimmed = typeText.Trim();
        return trimmed.EndsWith("?", StringComparison.Ordinal)
            || (trimmed.StartsWith("Optional<", StringComparison.Ordinal) && trimmed.EndsWith(">", StringComparison.Ordinal));
    }

    private static KernelDiagnostic Error(string id, string message, SourceSpan span) =>
        new(id, KernelDiagnosticSeverity.Error, message, span);
}
