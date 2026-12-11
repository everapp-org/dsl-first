# Minimal DSL-First in C# / .NET (grammar-hosted)

A complete, runnable grammar-hosted pipeline in modern C# / .NET: a text DSL is parsed by an ANTLR 4 grammar, and a generator emits C# source files from it via Roslyn (`Microsoft.CodeAnalysis.CSharp`). It models an **Agent state machine** (the same domain as [`../java-antlr-minimal`](../java-antlr-minimal) and [`../clojure-edn-minimal`](../clojure-edn-minimal), so you can compare the implementations side by side).

This README is for an implementer building the pipeline by hand.

## Files

| File | Role |
|------|------|
| `Resources/domain.dsl` | **The DSL** — the Agent model, in text form |
| `Grammar/MyDSL.g4` | **The grammar** — ANTLR 4 rules for the DSL's syntax |
| `Grammar/Generated/` | **Committed C# lexer & parser** — pre-generated from `MyDSL.g4` so `dotnet build` requires **zero Java** |
| `Generator/MainGenerator.cs` | **The deriver** — parses the DSL and emits pure-LF C# via Roslyn `SyntaxFactory` |
| `DslGenerator.csproj` | Build: .NET 10 SDK + pure-.NET ANTLR runtime (`Antlr4.Runtime.Standard`) + Roslyn (`Microsoft.CodeAnalysis.CSharp`) |

## The pipeline

The model (`Resources/domain.dsl`):

```
domain Agent {
    states { OFF, IDLE, WORKING }
    transitions {
        activate: OFF -> IDLE
        assignTask: IDLE -> WORKING
        completeTask: WORKING -> IDLE
    }
}
```

1. **Grammar → parser.** `MyDSL.g4` defines the syntax; its generated C# lexer and parser are committed under `Grammar/Generated/` so everyday `dotnet build` / `dotnet run` needs **only the .NET SDK — no Java/JDK required** (even on locked-down corporate Windows machines).
2. **Parse.** `MainGenerator` reads `Resources/domain.dsl` using the pure-.NET `Antlr4.Runtime.Standard` runtime and walks the parse tree for the domain name, its states, and its transitions.
3. **Generate.** It uses Roslyn's `SyntaxFactory` API (`NormalizeWhitespace(eol: "\n")`) to emit two deterministic, pure-LF C# files into `bin/generated-sources/dsl/Everapp/Generated/`: the `AgentState` enum and a sealed stateful `Agent` class with one guarded method per transition.

You wrote `domain.dsl`; both `.cs` files were *derived* — never hand-written, and regenerated whenever the DSL changes.

## What you get

The 8-line model above expands into two compilable source files. You can read them
right here — [`generated-preview/`](generated-preview/) holds committed copies so you
don't need a toolchain — but the build is what actually produces them.

`AgentState.cs` — derived from the `states` block:

```csharp
public enum AgentState { OFF, IDLE, WORKING }
```

`Agent.cs` — derived from the `transitions` block. Each transition becomes a
**guarded** method: it can only fire from its declared source state, so illegal
moves throw `InvalidOperationException` instead of silently corrupting state. None of this was hand-written.

```csharp
public sealed class Agent
{
    public AgentState State { get; private set; } = AgentState.OFF;

    public void Activate()
    {
        Require(State == AgentState.OFF, "activate");
        State = AgentState.IDLE;
    }
    public void AssignTask()
    {
        Require(State == AgentState.IDLE, "assignTask");
        State = AgentState.WORKING;
    }
    public void CompleteTask()
    {
        Require(State == AgentState.WORKING, "completeTask");
        State = AgentState.IDLE;
    }

    private void Require(bool allowed, string action)
    {
        if (!allowed)
            throw new InvalidOperationException("Cannot " + action + " from state " + State);
    }
}
```

That is the methodology's payoff in miniature: a few lines of model, expanded by a
*deterministic* generator (cheap CPU) into correct-by-construction code — no drift,
no hallucination. Add a transition to `domain.dsl`, rerun, and a new guarded method
appears; remove a state and references to it vanish.

## Run it

You need only the **.NET 10 SDK** (works identically on Windows, Linux, and macOS — **no Java/JDK required**).

```bash
dotnet build                         # compile generator (pure .NET)
dotnet run                           # run MainGenerator -> bin/generated-sources/dsl/Everapp/Generated
dotnet run -- --verify-preview       # regenerate and verify against generated-preview/ (exit 1 on drift)
dotnet run -- --update-preview       # regenerate and refresh generated-preview/
```

The real output lands in `bin/` (git-ignored). The committed copies in
[`generated-preview/`](generated-preview/) are there purely so the output is readable
on GitHub without building.

If you change `domain.dsl` or the generator, refresh those copies in the
same commit so they don't drift. You can use the cross-platform `dotnet run` commands above, or the thin shell wrappers:

```powershell
# Windows (PowerShell)
./verify-generated-preview.ps1
./verify-generated-preview.ps1 -Update
```

```bash
# Linux / macOS (bash)
./verify-generated-preview.sh
./verify-generated-preview.sh --update
```

See [`generated-preview/README.md`](generated-preview/README.md) for the full workflow.

### Zero-Java note for corporate Windows .NET projects

`Antlr4.Runtime.Standard` is 100% pure C#/.NET, whereas ANTLR's grammar compiler (`antlr4` / `Antlr4BuildTasks`) invokes Java when recompiling `.g4` files. This example commits `Grammar/Generated/MyDSL{Lexer,Parser}.cs` so normal builds, CI, and edits to `Resources/domain.dsl` never need Java. You only need to regenerate `Grammar/Generated/` if you modify `Grammar/MyDSL.g4` (using `antlr4` or the Node-based [`antlr-ng`](https://www.antlr-ng.org/) CLI).

For greenfield **pure-.NET** projects where you never want ANTLR at all, prefer:
- **In-compiler Roslyn Source Generator:** [`../csharp-roslyn-sourcegen`](../csharp-roslyn-sourcegen/README.md) (zero external codegen step)
- **Data-hosted YAML + Roslyn AST gates:** [`../csharp-yaml-gates`](../csharp-yaml-gates/README.md)
- **Native .NET parser libraries** (NuGet-only, zero Java): **Superpower**, **Pidgin**, **Parlot**, or **Farkle** paired with Roslyn `SyntaxFactory`.

(In a real project the generator runs automatically as an MSBuild `<Target Name="GenerateFromDsl" BeforeTargets="CoreCompile">` step or as a Roslyn incremental source generator (`IIncrementalGenerator`) — see §8 of the [Methodology Guide](../../dsl_first_methodology/DSL_FIRST_METHODOLOGY_GUIDE.md).)
