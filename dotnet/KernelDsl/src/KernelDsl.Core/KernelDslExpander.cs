using System.Collections.Immutable;

#if KERNEL_DSL_EMBEDDED
namespace Everapp.KernelDsl.Embedded;
#else
namespace Everapp.KernelDsl;
#endif

/// <summary>
/// Expands Kernel DSL v1.3 wildcard (<c>*</c>) transitions per <c>KERNEL_DSL.md</c> §6:
/// <list type="bullet">
///   <item>A transition with source <c>*</c> expands to one transition for each state that is NOT declared <c>final</c>, in the order of <c>states</c>, in the place of the <c>*</c> transition.</item>
///   <item>A transition with a named source replaces the entire expanded transition that has the same <c>(source, target, trigger)</c>, with its own <c>if</c>, <c>else</c>, <c>emits</c>, and <c>do</c>.</item>
/// </list>
/// </summary>
public static class KernelDslExpander
{
    public static EquatableArray<TransitionDecl> ExpandTransitions(ModelDecl model)
    {
        if (model.Transitions.IsEmpty)
        {
            return EquatableArray<TransitionDecl>.Empty;
        }

        var finalStates = new HashSet<string>(StringComparer.Ordinal);
        foreach (FinalDecl finalDecl in model.Finals)
        {
            foreach (NameRef s in finalDecl.States)
            {
                finalStates.Add(s.Name);
            }
        }

        var nonFinalStates = new List<string>();
        if (model.States is not null)
        {
            foreach (StateDecl state in model.States.States)
            {
                if (!finalStates.Contains(state.Name))
                {
                    nonFinalStates.Add(state.Name);
                }
            }
        }

        // Index named transitions by (source, target, trigger) and determine which ones
        // override a wildcard expansion (regardless of whether declared before or after `*`).
        var namedOverrides = new Dictionary<(string Source, string Target, string Trigger), TransitionDecl>();
        foreach (TransitionDecl t in model.Transitions)
        {
            if (!t.IsWildcard)
            {
                namedOverrides[(t.Source, t.Target, t.Trigger)] = t;
            }
        }

        var overriddenKeys = new HashSet<(string Source, string Target, string Trigger)>();
        foreach (TransitionDecl t in model.Transitions)
        {
            if (t.IsWildcard)
            {
                foreach (string stateName in nonFinalStates)
                {
                    var key = (stateName, t.Target, t.Trigger);
                    if (namedOverrides.ContainsKey(key))
                    {
                        overriddenKeys.Add(key);
                    }
                }
            }
        }

        var expanded = ImmutableArray.CreateBuilder<TransitionDecl>();
        foreach (TransitionDecl t in model.Transitions)
        {
            if (t.IsWildcard)
            {
                foreach (string stateName in nonFinalStates)
                {
                    var key = (stateName, t.Target, t.Trigger);
                    if (namedOverrides.TryGetValue(key, out TransitionDecl? explicitRow))
                    {
                        expanded.Add(explicitRow);
                    }
                    else
                    {
                        expanded.Add(t with { Source = stateName, IsWildcard = false });
                    }
                }
            }
            else
            {
                var key = (t.Source, t.Target, t.Trigger);
                if (!overriddenKeys.Contains(key))
                {
                    expanded.Add(t);
                }
            }
        }

        return new EquatableArray<TransitionDecl>(expanded.ToImmutable());
    }
}
