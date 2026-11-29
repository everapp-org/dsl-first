# Compile-Time Roslyn Incremental Source Generator in C# / .NET (`csharp_13_win_compiler`)

A complete, zero-external-step pipeline in modern C# 13 / .NET 10 demonstrating the **`csharp_13_win_compiler`** Target Profile (`TARGET_DSL.md` §5.3 Variant C):

1. **In-Compiler Derivation (`IIncrementalGenerator`):** `KernelDslIncrementalGenerator` runs inside the C# compiler (`csc`) during `dotnet build` and inside the IDE. It reads `<AdditionalFiles Include="..\..\model\domain.dsl" />` and emits `AgentState.g.cs` and `Agent.g.cs` via Roslyn `SyntaxFactory` — with no external CLI generator step.
2. **Partial Class Extensibility:** The generated `Agent` class is `public sealed partial class Agent` and declares `partial void OnTransitioned(...)`, allowing hand-written code (`AgentWindowsExtensions.cs`) to attach audit/telemetry hooks without touching generated files.
3. **Windows-First + Linux/macOS Portability (`CA1416`):** `AgentWindowsExtensions.cs` demonstrates `[SupportedOSPlatform("windows")]` guarded by `OperatingSystem.IsWindows()` so Windows-specific extensions are compile-time verified while the runtime executes cleanly on Windows, Linux, and macOS.

## Run it

```bash
cd examples/csharp-roslyn-sourcegen

dotnet test
```

Because `<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>` is enabled in `src/AgentRuntime/AgentRuntime.csproj`, you can also inspect the compiler-emitted `.g.cs` files after building at:

```
src/AgentRuntime/obj/generated/DslSourceGenerator/Everapp.SourceGen.KernelDslIncrementalGenerator/
  ├── AgentState.g.cs
  └── Agent.g.cs
```
