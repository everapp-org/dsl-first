using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Everapp.Generated;

/// <summary>
/// Hand-written partial companion to the compiler-generated `Agent` class (`Agent.g.cs`).
///
/// Demonstrates `csharp_13_win_compiler`:
/// 1. Plugs into the `partial void OnTransitioned(...)` hook emitted by `KernelDslIncrementalGenerator`.
/// 2. Provides a Windows-primary platform extension guarded by `[SupportedOSPlatform("windows")]`
///    (verified at compile time by Roslyn analyzer `CA1416`) while remaining 100% portable on Linux and macOS.
/// </summary>
public sealed partial class Agent
{
    private readonly List<string> _auditTrail = [];

    public IReadOnlyList<string> AuditTrail => _auditTrail;

    partial void OnTransitioned(string action, AgentState fromState, AgentState toState)
    {
        _auditTrail.Add($"{action}:{fromState}->{toState}");
    }

    /// <summary>
    /// Cross-platform host summary that safely delegates to Windows-specific telemetry when running on Windows,
    /// while running cleanly on Linux and macOS.
    /// </summary>
    public string DescribeHostLane() =>
        OperatingSystem.IsWindows()
            ? DescribeWindowsNativeHost()
            : $"Portable-UNIX ({RuntimeInformation.OSDescription.Trim()}): State={State}";

    /// <summary>
    /// Windows-specific extension guarded by `[SupportedOSPlatform("windows")]`.
    /// Any unguarded call from cross-platform code fails compilation under `CA1416`.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public string DescribeWindowsNativeHost() =>
        $"Windows-Native ({Environment.OSVersion.VersionString}): State={State}";
}
