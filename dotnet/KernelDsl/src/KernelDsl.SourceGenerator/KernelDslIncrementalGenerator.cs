using System.Collections.Immutable;
using System.Text;
using Everapp.KernelDsl.Embedded;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Everapp.KernelDsl.SourceGenerator;

/// <summary>
/// Production-grade Roslyn Incremental Source Generator (<see cref="IIncrementalGenerator"/>)
/// for Kernel DSL v1.3.
///
/// Consumes <c>&lt;AdditionalFiles Include="**/*.dsl" /&gt;</c>, validates every §4 syntax and §6
/// well-formedness rule with exact <c>.dsl</c> file line/column IDE diagnostics (<c>KDSL001</c>–<c>KDSL030</c>),
/// and emits deterministic pure-LF C# 13 state machines, events, service catalogs, and wirings.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class KernelDslIncrementalGenerator : IIncrementalGenerator
{
    public const string CompileStepTrackingName = "KernelDslCompile";

    private static readonly DiagnosticDescriptor SyntaxErrorDescriptor = new(
        DiagnosticIds.SyntaxError, "Kernel DSL syntax error", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor UndeclaredStateDescriptor = new(
        DiagnosticIds.UndeclaredState, "Undeclared state in transition", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor UndeclaredElseStateDescriptor = new(
        DiagnosticIds.UndeclaredElseState, "Undeclared else target state", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor TransitionFromFinalStateDescriptor = new(
        DiagnosticIds.TransitionFromFinalState, "Transition from final state", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor DuplicateStateDescriptor = new(
        DiagnosticIds.DuplicateState, "Duplicate state declaration", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor DuplicateInitialDescriptor = new(
        DiagnosticIds.DuplicateInitial, "Duplicate initial declaration", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor DuplicateFinalDescriptor = new(
        DiagnosticIds.DuplicateFinal, "Duplicate final declaration", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor UndeclaredInitialOrFinalDescriptor = new(
        DiagnosticIds.UndeclaredInitialOrFinalState, "Undeclared state in initial or final", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor InitialStateIsFinalDescriptor = new(
        DiagnosticIds.InitialStateIsFinal, "Initial state cannot be final", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor UnreachableStateDescriptor = new(
        DiagnosticIds.UnreachableState, "State is unreachable from initial state", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor WildcardWithoutStatesDescriptor = new(
        DiagnosticIds.WildcardWithoutStates, "Wildcard transition requires states block", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor PartialStateValuesDescriptor = new(
        DiagnosticIds.PartialStateValues, "Inconsistent state wire values", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor DuplicateStateValueDescriptor = new(
        DiagnosticIds.DuplicateStateValue, "Duplicate state wire value", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor MultipleNoneStatesDescriptor = new(
        DiagnosticIds.MultipleNoneStates, "Multiple states with value none", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor UndeclaredStateFieldDescriptor = new(
        DiagnosticIds.UndeclaredStateField, "Undeclared field in states in", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor NoneRequiresOptionalStateFieldDescriptor = new(
        DiagnosticIds.NoneRequiresOptionalStateField, "State value none requires optional state field", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor NotBuiltMissingReasonDescriptor = new(
        DiagnosticIds.NotBuiltMissingReason, "Not-built operation missing reason", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor BuiltOperationHasReasonDescriptor = new(
        DiagnosticIds.BuiltOperationHasReason, "Built operation cannot declare reason", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor DuplicateWiringNameDescriptor = new(
        DiagnosticIds.DuplicateWiringName, "Duplicate wiring name", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor UnresolvedWiringEndpointDescriptor = new(
        DiagnosticIds.UnresolvedWiringEndpoint, "Unresolved wiring endpoint", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor MissingWiringFieldDescriptor = new(
        DiagnosticIds.MissingWiringField, "Missing wiring field or parameter", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor WiringTypeMismatchDescriptor = new(
        DiagnosticIds.WiringTypeMismatch, "Wiring endpoint type mismatch", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);
    private static readonly DiagnosticDescriptor DuplicateTransitionDescriptor = new(
        DiagnosticIds.DuplicateTransition, "Duplicate transition declaration", "{0}", "KernelDsl", DiagnosticSeverity.Error, true);

    private static readonly ImmutableDictionary<string, DiagnosticDescriptor> Descriptors =
        ImmutableDictionary.CreateRange(StringComparer.Ordinal, new[]
        {
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.SyntaxError, SyntaxErrorDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.UndeclaredState, UndeclaredStateDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.UndeclaredElseState, UndeclaredElseStateDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.TransitionFromFinalState, TransitionFromFinalStateDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.DuplicateState, DuplicateStateDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.DuplicateInitial, DuplicateInitialDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.DuplicateFinal, DuplicateFinalDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.UndeclaredInitialOrFinalState, UndeclaredInitialOrFinalDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.InitialStateIsFinal, InitialStateIsFinalDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.UnreachableState, UnreachableStateDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.WildcardWithoutStates, WildcardWithoutStatesDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.PartialStateValues, PartialStateValuesDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.DuplicateStateValue, DuplicateStateValueDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.MultipleNoneStates, MultipleNoneStatesDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.UndeclaredStateField, UndeclaredStateFieldDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.NoneRequiresOptionalStateField, NoneRequiresOptionalStateFieldDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.NotBuiltMissingReason, NotBuiltMissingReasonDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.BuiltOperationHasReason, BuiltOperationHasReasonDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.DuplicateWiringName, DuplicateWiringNameDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.UnresolvedWiringEndpoint, UnresolvedWiringEndpointDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.MissingWiringField, MissingWiringFieldDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.WiringTypeMismatch, WiringTypeMismatchDescriptor),
            new KeyValuePair<string, DiagnosticDescriptor>(DiagnosticIds.DuplicateTransition, DuplicateTransitionDescriptor)
        });

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<AdditionalText> dslFiles = context.AdditionalTextsProvider
            .Where(static file => file.Path.EndsWith(".dsl", StringComparison.OrdinalIgnoreCase));

        IncrementalValuesProvider<CompilationResult> compiled = dslFiles
            .Select(static (file, cancellationToken) =>
            {
                SourceText? text = file.GetText(cancellationToken);
                if (text is null)
                {
                    return new CompilationResult(null, EquatableArray<KernelDiagnostic>.Empty);
                }
                return KernelDslParser.Compile(text.ToString(), file.Path);
            })
            .WithTrackingName(CompileStepTrackingName);

        IncrementalValueProvider<ImmutableArray<CompilationResult>> allCompiled = compiled.Collect();

        context.RegisterSourceOutput(allCompiled, static (spc, results) =>
        {
            var validDocuments = new List<KernelDocument>();

            foreach (CompilationResult result in results)
            {
                foreach (KernelDiagnostic diag in result.Diagnostics)
                {
                    DiagnosticDescriptor descriptor = Descriptors.TryGetValue(diag.Id, out DiagnosticDescriptor? found)
                        ? found
                        : SyntaxErrorDescriptor;
                    spc.ReportDiagnostic(Diagnostic.Create(descriptor, diag.Span.ToRoslynLocation(), diag.Message));
                }

                if (result.Success && result.Document is not null)
                {
                    validDocuments.Add(result.Document);
                }
            }

            if (validDocuments.Count == 0)
            {
                return;
            }

            // Sort deterministically by normalized path so cross-file disambiguation is identical across OSes.
            validDocuments.Sort(static (a, b) => string.Compare(
                a.FilePath.Replace('\\', '/'),
                b.FilePath.Replace('\\', '/'),
                StringComparison.Ordinal));

            IReadOnlyList<GeneratedArtifact> artifacts = CSharpCodeEmitter.Emit(validDocuments);
            foreach (GeneratedArtifact artifact in artifacts)
            {
                spc.AddSource(artifact.FileName, SourceText.From(artifact.Content, Encoding.UTF8));
            }
        });
    }
}
