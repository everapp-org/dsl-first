using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

#if KERNEL_DSL_EMBEDDED
namespace Everapp.KernelDsl.Embedded;
#else
namespace Everapp.KernelDsl;
#endif

/// <summary>
/// 1-based line/column source location with exact character offsets in the normalized source text.
/// </summary>
public readonly record struct SourceSpan(
    string FilePath,
    int Start,
    int Length,
    int Line,
    int Column,
    int EndLine,
    int EndColumn)
{
    public static SourceSpan Empty(string filePath) => new(filePath, 0, 0, 1, 1, 1, 1);

    public Location ToRoslynLocation()
    {
        int startLine = Math.Max(0, Line - 1);
        int startCol = Math.Max(0, Column - 1);
        int endLine = Math.Max(startLine, EndLine - 1);
        int endCol = Math.Max(0, EndColumn - 1);
        if (endLine == startLine && endCol < startCol)
        {
            endCol = startCol;
        }
        return Location.Create(
            FilePath,
            new TextSpan(Math.Max(0, Start), Math.Max(0, Length)),
            new LinePositionSpan(new LinePosition(startLine, startCol), new LinePosition(endLine, endCol)));
    }

    public string FormatMsBuildLocation() => $"{FilePath}({Line},{Column})";
}

public enum KernelDiagnosticSeverity
{
    Error,
    Warning,
    Info
}

public sealed record KernelDiagnostic(
    string Id,
    KernelDiagnosticSeverity Severity,
    string Message,
    SourceSpan Span)
{
    public string FormatMsBuild()
    {
        string level = Severity switch
        {
            KernelDiagnosticSeverity.Error => "error",
            KernelDiagnosticSeverity.Warning => "warning",
            _ => "info"
        };
        return $"{Span.FormatMsBuildLocation()}: {level} {Id}: {Message}";
    }
}

public static class DiagnosticIds
{
    public const string SyntaxError = "KDSL001";
    public const string UndeclaredState = "KDSL010";
    public const string UndeclaredElseState = "KDSL011";
    public const string TransitionFromFinalState = "KDSL012";
    public const string DuplicateState = "KDSL013";
    public const string DuplicateInitial = "KDSL014";
    public const string DuplicateFinal = "KDSL015";
    public const string UndeclaredInitialOrFinalState = "KDSL016";
    public const string InitialStateIsFinal = "KDSL017";
    public const string UnreachableState = "KDSL018";
    public const string WildcardWithoutStates = "KDSL019";
    public const string PartialStateValues = "KDSL020";
    public const string DuplicateStateValue = "KDSL021";
    public const string MultipleNoneStates = "KDSL022";
    public const string UndeclaredStateField = "KDSL023";
    public const string NoneRequiresOptionalStateField = "KDSL024";
    public const string NotBuiltMissingReason = "KDSL025";
    public const string BuiltOperationHasReason = "KDSL026";
    public const string DuplicateWiringName = "KDSL027";
    public const string UnresolvedWiringEndpoint = "KDSL028";
    public const string MissingWiringField = "KDSL029";
    public const string WiringTypeMismatch = "KDSL030";
    public const string DuplicateTransition = "KDSL031";
}
