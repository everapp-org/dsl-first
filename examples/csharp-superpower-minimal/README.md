# Minimal DSL-First in C# / .NET (pure-.NET grammar-hosted)

A complete, runnable, **100% pure-.NET** grammar-hosted pipeline in modern C# 13 / .NET 10: a text DSL is lexed and parsed natively in C# by **[Superpower](https://github.com/datalust/superpower)** (zero Java, zero external parser-generator binary), and a generator emits C# source files from it via Roslyn (`Microsoft.CodeAnalysis.CSharp`). It models an **Agent state machine** (the same domain as [`../java-antlr-minimal`](../java-antlr-minimal) and [`../clojure-edn-minimal`](../clojure-edn-minimal), so you can compare the implementations side by side).

This README is for an implementer building the pipeline by hand.

## Files

| File | Role |
|------|------|
| `Resources/domain.dsl` | **The DSL** — the Agent model, in text form |
| `Parser/DslParser.cs` | **The grammar & parser** — pure-.NET Superpower tokenizer + combinator parser with line/column diagnostics |
| `Generator/MainGenerator.cs` | **The deriver** — parses the DSL and emits pure-LF C# via Roslyn `SyntaxFactory` |
| `DslGenerator.csproj` | Build: .NET 10 SDK + `Superpower` + Roslyn (`Microsoft.CodeAnalysis.CSharp`) — zero Java |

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

1. **Tokenize, parse & validate (pure .NET).** `DslParser` defines the minimal 4-rule DSL grammar directly in C# using Superpower's two-stage `TokenizerBuilder` + `TokenListParser`, produces a typed `DomainModel` (with exact line/column syntax errors), and runs `Validate(model)` to refuse duplicate states, duplicate actions, or transitions referencing undeclared states — requiring **only the .NET SDK (no Java/JDK)** even on locked-down corporate Windows machines.
2. **Generate & verify.** `MainGenerator` uses Roslyn's `SyntaxFactory` API (`NormalizeWhitespace(eol: "\n")`) to emit two deterministic, pure-LF C# files into `bin/generated-sources/dsl/Everapp/Generated/`: the `AgentState` enum and a sealed stateful `Agent` class with one guarded method per transition. Running `--verify-preview` checks freshness against `generated-preview/` *and* compiles the emitted C# in memory via Roslyn `CSharpCompilation` to verify 0 compiler errors without coupling the generator build to generated output.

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

You need only the **.NET 10 SDK** (works identically on Windows, Linux, and macOS — **no Java/JDK or Python required**).

```bash
dotnet build                         # compile generator (100% pure .NET)
dotnet run                           # run MainGenerator -> bin/generated-sources/dsl/Everapp/Generated
dotnet run -- --verify-preview       # regenerate and verify against generated-preview/ (exit 1 on drift)
dotnet run -- --update-preview       # regenerate and refresh generated-preview/
```

The real output lands in `bin/` (git-ignored). The committed copies in
[`generated-preview/`](generated-preview/) are there purely so the output is readable
on GitHub without building.

If you change `domain.dsl`, the parser, or the generator, refresh those copies in the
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

### Scope & other pure-.NET options in this repo

This example intentionally implements the minimal 4-rule state-machine subset (`domain`, `states`, `transitions`, `transition`) for 1:1 readability alongside `java-antlr-minimal` and `clojure-edn-minimal`. `generated-preview/*.cs` are excluded from `DslGenerator.csproj` compilation so a broken model edit cannot break the generator itself; instead, `--verify-preview` compiles the emitted syntax trees in memory via Roslyn (`CSharpCompilation`) on every run and in CI.

- **In-compiler Roslyn Source Generator:** [`../csharp-roslyn-sourcegen`](../csharp-roslyn-sourcegen/README.md) (`IIncrementalGenerator` — runs inside `csc` during `dotnet build` with zero external script)
- **Data-hosted YAML + Roslyn AST gates:** [`../csharp-yaml-gates`](../csharp-yaml-gates/README.md) (10 declared gates + 15 planted failures)
- **Alternative native .NET parser libraries:** **Pidgin**, **Parlot**, or **Farkle** (for table-driven LR(1) grammars) drop into the exact same pure-.NET pipeline with zero Java dependency.

(In a real project the generator runs automatically as an MSBuild `<Target Name="GenerateFromDsl" BeforeTargets="CoreCompile">` step or as a Roslyn incremental source generator (`IIncrementalGenerator`) — see §8 of the [Methodology Guide](../../dsl_first_methodology/DSL_FIRST_METHODOLOGY_GUIDE.md).)
