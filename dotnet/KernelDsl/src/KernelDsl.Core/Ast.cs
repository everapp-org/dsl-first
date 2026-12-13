#if KERNEL_DSL_EMBEDDED
namespace Everapp.KernelDsl.Embedded;
#else
namespace Everapp.KernelDsl;
#endif

public sealed record KernelDocument(
    string FilePath,
    EquatableArray<DomainDecl> Domains);

public sealed record DomainDecl(
    string Name,
    SourceSpan NameSpan,
    string? Description,
    EquatableArray<LevelDecl> Levels,
    EquatableArray<ConstraintDecl> Constraints,
    EquatableArray<WiringDecl> Wirings,
    SourceSpan Span);

public sealed record LevelDecl(
    string Name,
    SourceSpan NameSpan,
    EquatableArray<ModelDecl> Models,
    EquatableArray<ServiceDecl> Services,
    SourceSpan Span);

public sealed record ModelDecl(
    string Name,
    SourceSpan NameSpan,
    string? Description,
    EquatableArray<FieldDecl> Fields,
    StatesBlockDecl? States,
    EquatableArray<InitialDecl> Initials,
    EquatableArray<FinalDecl> Finals,
    EquatableArray<TransitionDecl> Transitions,
    EquatableArray<InvariantDecl> Invariants,
    SourceSpan Span)
{
    public string? EffectiveInitialState =>
        Initials.Count > 0
            ? Initials[0].StateName
            : (States is not null && States.States.Count > 0 ? States.States[0].Name : null);

    public bool HasExplicitInitial => Initials.Count > 0;
}

public sealed record FieldDecl(
    string Name,
    SourceSpan NameSpan,
    string TypeText,
    SourceSpan TypeSpan,
    SourceSpan Span);

public sealed record StatesBlockDecl(
    string? StateFieldName,
    SourceSpan? StateFieldSpan,
    EquatableArray<StateDecl> States,
    SourceSpan Span);

public enum StateValueKind
{
    Unspecified,
    Literal,
    None
}

public sealed record StateDecl(
    string Name,
    SourceSpan NameSpan,
    StateValueKind ValueKind,
    string? LiteralValue,
    SourceSpan? ValueSpan,
    SourceSpan Span);

public sealed record InitialDecl(
    string StateName,
    SourceSpan StateSpan,
    SourceSpan Span);

public sealed record FinalDecl(
    EquatableArray<NameRef> States,
    SourceSpan Span);

public sealed record NameRef(
    string Name,
    SourceSpan Span);

public sealed record TransitionDecl(
    string Source,
    bool IsWildcard,
    SourceSpan SourceSpan,
    string Target,
    SourceSpan TargetSpan,
    string Trigger,
    SourceSpan TriggerSpan,
    EquatableArray<NameRef> Parameters,
    string? Condition,
    SourceSpan? ConditionSpan,
    string? ElseTarget,
    SourceSpan? ElseTargetSpan,
    EquatableArray<NameRef> Emits,
    EquatableArray<NameRef> Actions,
    SourceSpan Span);

public sealed record InvariantDecl(
    string Text,
    SourceSpan Span);

public sealed record ServiceDecl(
    string Name,
    SourceSpan NameSpan,
    string? Description,
    EquatableArray<OperationDecl> Operations,
    SourceSpan Span);

public enum OperationStatus
{
    Ready,
    InProgress,
    NotBuilt
}

public sealed record OperationDecl(
    string Name,
    SourceSpan NameSpan,
    EquatableArray<TypedParamDecl> Parameters,
    ReturnSpecDecl? Returns,
    bool HasExplicitStatus,
    OperationStatus Status,
    SourceSpan? StatusSpan,
    string? Reason,
    SourceSpan? ReasonSpan,
    SourceSpan Span);

public sealed record TypedParamDecl(
    string Name,
    SourceSpan NameSpan,
    string? TypeText,
    SourceSpan? TypeSpan,
    SourceSpan Span);

public sealed record ReturnSpecDecl(
    bool IsMany,
    EquatableArray<TypedParamDecl> Fields,
    SourceSpan Span);

public sealed record WiringDecl(
    string Name,
    SourceSpan NameSpan,
    string? Description,
    EndpointRef From,
    EndpointRef To,
    SourceSpan Span);

public sealed record EndpointRef(
    string ServiceName,
    string OperationName,
    string FieldName,
    SourceSpan Span);

public enum ConstraintKind
{
    Forbid,
    Allow
}

public enum ConstraintTargetKind
{
    Package,
    Domain
}

public sealed record ConstraintDecl(
    ConstraintKind Kind,
    ConstraintTargetKind TargetKind,
    string Target,
    SourceSpan Span);

public sealed record ParseResult(
    KernelDocument? Document,
    EquatableArray<KernelDiagnostic> Diagnostics)
{
    public bool Success => Document is not null && !Diagnostics.Any(d => d.Severity == KernelDiagnosticSeverity.Error);
}

public sealed record CompilationResult(
    KernelDocument? Document,
    EquatableArray<KernelDiagnostic> Diagnostics)
{
    public bool Success => Document is not null && !Diagnostics.Any(d => d.Severity == KernelDiagnosticSeverity.Error);
}
