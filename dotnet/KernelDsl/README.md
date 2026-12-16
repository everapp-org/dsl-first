# Kernel DSL v1.3 — Pure-.NET Compiler, Roslyn Source Generator & Test Generator

A first-class, production-grade, **100% pure-.NET grammar-hosted meta-programming toolchain** for the full [Kernel DSL v1.3](../../dsl_first_methodology/KERNEL_DSL.md) metamodel (M2) — **zero Java, zero Python, zero bash scripts**, built for corporate Windows, Linux, and macOS `.NET` teams decoding legacy systems, modeling domains, and deterministically compiling `.dsl` models into typed C# 13 code, xUnit/NUnit test suites, and living documentation.

## Meta-Programming Architecture

> **Just using the generated types?** You don't need to know Roslyn or compiler internals — skip straight to [Quick Start](#quick-start) or [Using the Roslyn Source Generator](#using-the-roslyn-source-generator-in-your-own-csproj).

`dotnet/KernelDsl` implements the **grammar-hosted compile-time meta-programming** binding described in the [root README](../../README.md#under-the-hood-deterministic-meta-programming) as a four-stage deterministic pipeline:

1. **Parse (M1 → Value-Equatable AST):** A context-aware §4 EBNF parser turns `.dsl` files into immutable, value-equatable AST records (`EquatableArray<T>`, exact `SourceSpan`) designed for Roslyn incremental pipeline caching.
2. **Validate, Expand & Name-Resolve (§6 Semantics):** Enforces every well-formedness rule (`KDSL001`–`KDSL031`), expands `*` wildcard transitions with named overrides, checks state reachability and wiring type compatibility, and reserves every emitted namespace, type, enum member, method, and file name through a unified cross-file `CompilationNameMap` / `SymbolScope` so generated code is collision-free.
3. **AST-Driven Emission (`Roslyn SyntaxFactory`):** Emits pure-LF C# 13 state machines, events, service catalogs, wirings, xUnit/NUnit 4 test suites (`global::`-qualified, `xUnit2013`-clean), and Markdown/Mermaid living docs — either **in-compiler** during `dotnet build` via `IIncrementalGenerator` (`IncrementalStepRunReason.Cached` for unchanged `.dsl` files) or **ahead-of-time** via `KernelDsl.Cli`.
4. **Clean Extension Boundary:** Generated models are `partial` classes exposing typed guard delegates (`Guard*`, `Guard*WithArgs`, `partial void OnCheck*`), action hooks (`Action*`, `partial void OnDo*`), `OnTransitioned`, and read-only `CurrentTriggerArguments` (`ReadOnlyDictionary`), so hand-written code plugs into the generated backbone without ever editing generated files.

## Projects

| Project | Target(s) | Role |
|---|---|---|
| [`src/KernelDsl.Core`](src/KernelDsl.Core/KernelDsl.Core.csproj) | `netstandard2.0;net10.0` | Value-equatable AST (`EquatableArray<T>`, exact `SourceSpan`), context-aware §4 EBNF parser, full §6 well-formedness validator (`KDSL001`–`KDSL031`), exact v1.3 `*` wildcard expander, Roslyn `SyntaxFactory` C# 13 emitter, xUnit/NUnit 4 test emitter (§5.2), and Markdown + Mermaid living-docs emitter (§5.3) |
| [`src/KernelDsl.SourceGenerator`](src/KernelDsl.SourceGenerator/KernelDsl.SourceGenerator.csproj) | `netstandard2.0` | Self-contained Roslyn `IIncrementalGenerator` consuming `<AdditionalFiles Include="**/*.dsl" />`, caching unchanged `.dsl` files across IDE edits (`IncrementalStepRunReason.Cached`), and reporting exact `.dsl` file/line/column diagnostics in Visual Studio, Rider, and `dotnet build` |
| [`src/KernelDsl.Cli`](src/KernelDsl.Cli/KernelDsl.Cli.csproj) | `net10.0` (`dotnet tool`) | Cross-platform CLI (`check`, `emit-code`, `emit-tests`, `emit-docs`) with MSBuild-clickable `file(line,col): error KDSLxxx:` output |
| [`samples/KernelDsl.SampleRuntime`](samples/KernelDsl.SampleRuntime/KernelDsl.SampleRuntime.csproj) | `net10.0` | Compiles the real repository v1.3 models ([`invoice.dsl`](../../examples/kernel-dsl-v1.3/invoice.dsl), [`device.dsl`](../../examples/kernel-dsl-v1.3/device.dsl), [`ikc4_tot.dsl`](../../examples/kernel-dsl-v1.3/ikc4_tot.dsl)) directly inside `csc` via `KernelDsl.SourceGenerator` |
| [`tests/KernelDsl.Tests`](tests/KernelDsl.Tests/KernelDsl.Tests.csproj) | `net10.0` (xUnit) | 86 tests: full `check_kernel_grammar.py` parity (spec examples, 3 real v1.3 files, 7 valid, 20 invalid, 4 read checks), all §6 well-formedness planted failures (incl. wiring endpoint ambiguity & duplicate transitions `KDSL031`), exact 99-row `ikc4_tot.dsl` expansion, cross-file & unified `SymbolScope` collision-free C# emission (`value__`, `System.Object`, `Tests`/`Xunit`/`NUnit`, `global::` framework refs), required trigger parameters & read-only `CurrentTriggerArguments`, repeated-action counting, xUnit2013-clean §5.2 test execution, Roslyn cache-hit & diagnostic span checks, CRLF resilience, and runtime behavior |

## Quick Start

You need only the **.NET 10 SDK** (works identically on Windows, Linux, and macOS):

```bash
cd dotnet/KernelDsl

# Build all projects and run all 86 tests (including compiling invoice.dsl, device.dsl, and ikc4_tot.dsl)
dotnet test

# Validate any .dsl file or folder (MSBuild/VS/Rider clickable file(line,col) diagnostics)
dotnet run --project src/KernelDsl.Cli -- check ../../examples/kernel-dsl-v1.3

# Generate pure-LF C# 13 state machines, events, service catalogs, and wirings
dotnet run --project src/KernelDsl.Cli -- emit-code ../../examples/kernel-dsl-v1.3 --out out/code

# Generate xUnit or NUnit 4 test suites (initial state, expanded transitions, guards, final states, wire values, not-built refusals)
dotnet run --project src/KernelDsl.Cli -- emit-tests ../../examples/kernel-dsl-v1.3 --out out/tests --framework xunit
dotnet run --project src/KernelDsl.Cli -- emit-tests ../../examples/kernel-dsl-v1.3 --out out/tests-nunit --framework nunit

# Generate Markdown reference + Mermaid stateDiagram-v2 living docs
dotnet run --project src/KernelDsl.Cli -- emit-docs ../../examples/kernel-dsl-v1.3 --out out/docs
```

## Installing `kernel-dsl` Once as a Pure-.NET CLI Tool

If your target project only copied `dsl_first_methodology/` (and has only the `.NET` SDK — no Python, no Java), pack and install `Everapp.KernelDsl.Cli` once from a local `.nupkg` (or push the `.nupkg` to your internal NuGet feed):

```powershell
# Works identically in Windows PowerShell and Linux/macOS bash:
dotnet pack path/to/dsl-first/dotnet/KernelDsl/src/KernelDsl.Cli -c Release -o ./nupkgs
dotnet tool install --global --add-source ./nupkgs Everapp.KernelDsl.Cli

# Now validate or emit from ANY .NET project directory:
kernel-dsl check model/domain.dsl
kernel-dsl emit-code model/domain.dsl --out generated/code
kernel-dsl emit-tests model/domain.dsl --out generated/tests --framework xunit
```

*(You can also run `dotnet pack path/to/dsl-first/dotnet/KernelDsl/src/KernelDsl.SourceGenerator -c Release -o ./nupkgs` to distribute the Roslyn `IIncrementalGenerator` as a single self-contained analyzer `.nupkg`.)*

## Using the Roslyn Source Generator in Your Own `.csproj`

Because `KernelDsl.SourceGenerator` embeds `KernelDsl.Core` into a single self-contained `netstandard2.0` analyzer assembly, it works **100% offline** with **zero transitive NuGet loading workarounds** in `dotnet build`, Visual Studio, and Rider.

### Option 1 — Standalone / Corporate / Offline Repos (Local `.nupkg` or Internal NuGet Feed — Recommended)

Pack `Everapp.KernelDsl.SourceGenerator` once into a local `./nupkgs` folder (or publish it to your internal NuGet feed):

```powershell
dotnet pack path/to/dsl-first/dotnet/KernelDsl/src/KernelDsl.SourceGenerator -c Release -o ./nupkgs
```

Point a repo-local `NuGet.Config` at `./nupkgs` (works completely offline — no external NuGet access required):

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="local-kerneldsl" value="./nupkgs" />
  </packageSources>
</configuration>
```

Then reference the package and include your `.dsl` models as `<AdditionalFiles>` in your `.csproj`:

```xml
<ItemGroup>
  <PackageReference Include="Everapp.KernelDsl.SourceGenerator" Version="1.3.0" PrivateAssets="all" />
  <AdditionalFiles Include="model/**/*.dsl" />
</ItemGroup>
```

Every `dotnet build` (and Visual Studio / Rider background build) now validates every `.dsl` file (`KDSL001`–`KDSL031` with exact clickable `file(line,col)` spans) and emits typed C# 13 code directly inside `csc`.

> **Modeling a legacy codebase non-invasively?** If you don't want generated types added to legacy production projects yet, put the `<PackageReference>` + `<AdditionalFiles Include="..\model\**\*.dsl" />` into a tiny standalone `ModelValidation.csproj` (or test project) so `dotnet build` / `dotnet test` still enforces the model on every build without touching production `.csproj` files.

### Option 2 — Monorepo / Alongside `dsl-first` (`<ProjectReference>`)

```xml
<ItemGroup>
  <ProjectReference Include="path/to/dotnet/KernelDsl/src/KernelDsl.SourceGenerator/KernelDsl.SourceGenerator.csproj"
                    OutputItemType="Analyzer"
                    ReferenceOutputAssembly="false" />
  <AdditionalFiles Include="model/**/*.dsl" />
</ItemGroup>
```

## Diagnostic Codes (`KERNEL_DSL.md` §4 & §6)

| Code | Rule |
|---|---|
| `KDSL001` | Syntax error (§4 EBNF) |
| `KDSL010` | Undeclared source or target state in transition |
| `KDSL011` | Undeclared `else` target state |
| `KDSL012` | Transition emanates from a declared `final` state |
| `KDSL013` | Duplicate state declaration in `states` |
| `KDSL014` | Duplicate `initial` declaration in model |
| `KDSL015` | Duplicate `final` declaration in model |
| `KDSL016` | Undeclared state named in `initial` or `final` |
| `KDSL017` | `initial` state is also declared `final` |
| `KDSL018` | State is unreachable from explicitly declared `initial` state |
| `KDSL019` | Wildcard `*` source used without a `states` block |
| `KDSL020` | Partial state wire values (mix of valued and unvalued states) |
| `KDSL021` | Duplicate state wire literal value |
| `KDSL022` | Multiple states with value `none` |
| `KDSL023` | `states in <field>` references an undeclared field |
| `KDSL024` | State value `none` requires optional `states in` field (`T?` or `Optional<T>`) |
| `KDSL025` | `not-built` operation missing non-empty `reason` |
| `KDSL026` | Built operation (`ready` / `in-progress`) cannot declare `reason` |
| `KDSL027` | Duplicate wiring name in domain |
| `KDSL028` | Unresolved or ambiguous wiring `Service.Operation` endpoint |
| `KDSL029` | Missing wiring `returns` field or target parameter |
| `KDSL030` | Wiring endpoint type missing or mismatched |
| `KDSL031` | Duplicate transition declaration for the same `(source, target, trigger)` |
