# Contributing to DSL-First

> **Just want to *use* DSL-First in your own project?** You do not need to clone this repository or run any contributor scripts below. Copy [`dsl_first_methodology/`](dsl_first_methodology/) into your project (see [README — Getting Started](README.md#getting-started)), or pack the pure-.NET toolchain from [`dotnet/KernelDsl`](dotnet/KernelDsl/README.md).

This guide is for **contributors** editing the methodology specifications, grammar gates, runnable examples, or first-class language toolchains in `everapp-org/dsl-first`.

---

## 1. Repository Layout & Lane Prerequisites

You only need the toolchain for the lane(s) you touch. Each lane stays strictly native to its runtime — **never require a foreign runtime for another lane** (for example, the `.NET` lane requires **zero Java and zero Python**).

| Area you are changing | Paths | Required toolchain |
|---|---|---|
| **DSL Specifications & Grammar Gates** | `dsl_first_methodology/*.md`, `tools/*.py`, `examples/kernel-dsl-v1.3/` | Python 3.12+ and `pip install lark==1.3.1` |
| **C# / .NET Lane & Kernel DSL Compiler** | `dotnet/KernelDsl/`, `examples/csharp-*` | **.NET 10 SDK only** (zero Java, zero Python) |
| **Java Lane** | `examples/java-antlr-minimal/`, `examples/java-yaml-gates/` | JDK 21+ and Maven 3.9+ |
| **Python Lane** | `examples/python-toml-gates/` | Python 3.12+ (standard library only) |
| **Clojure Lane** | `examples/clojure-edn-*` | Clojure CLI (`clj`) + JDK 17+ |

---

## 2. Verification Commands by Lane

Run the verification suite for every area you modify before opening a pull request. CI (`.github/workflows/check.yml`) runs the grammar gates and the full `.NET` matrix on both `ubuntu-latest` and `windows-latest`.

### DSL Specifications & Grammar Gates (Contributor-Only)

Whenever you edit any EBNF block or example in `KERNEL_DSL.md`, `BEHAVIOR_DSL.md`, `VERIFICATION_DSL.md`, `CATALOG_DSL.md`, or `TARGET_DSL.md`:

```bash
# Linux / macOS (on Windows PowerShell use `python` or `py` instead of `python3`)
pip install lark==1.3.1
python3 tools/check_kernel_grammar.py
python3 tools/check_all_grammars.py
```

Both scripts extract the EBNF directly from the Markdown specifications and verify valid models, planted invalid models, and read checks with **0 failures**.

### C# / .NET Lane (Zero Java, Zero Python)

Works identically in Linux/macOS bash and Windows PowerShell:

```bash
# 1. Full Kernel DSL v1.3 compiler, Roslyn IIncrementalGenerator, CLI, and 86+ tests
dotnet test dotnet/KernelDsl/KernelDsl.slnx --nologo

# 2. Verify pure-.NET NuGet packaging (CLI tool + self-contained Roslyn analyzer)
dotnet pack dotnet/KernelDsl/src/KernelDsl.Cli -c Release -o /tmp/kdsl-pack --nologo
dotnet pack dotnet/KernelDsl/src/KernelDsl.SourceGenerator -c Release -o /tmp/kdsl-pack --nologo

# 3. Verify all C# runnable examples
dotnet run --project examples/csharp-superpower-minimal -- --verify-preview
dotnet test examples/csharp-yaml-gates/YamlGates.sln --nologo
dotnet test examples/csharp-roslyn-sourcegen/RoslynSourceGen.sln --nologo
```

### Java Lane

```bash
# Data-hosted YAML + reflection + JavacTask AST gates + 15 planted failures
mvn -f examples/java-yaml-gates/pom.xml verify

# Grammar-hosted ANTLR 4 + JavaPoet preview verification
bash examples/java-antlr-minimal/verify-generated-preview.sh
```

### Python & Clojure Lanes

```bash
# Python TOML gates + 14 planted failures (zero external dependencies)
python3 examples/python-toml-gates/verify_gates.py

# Clojure EDN examples
(cd examples/clojure-edn-minimal && clj -M -m minimal.core)
(cd examples/clojure-edn-contexts && clj -M -m contexts.core)
```

---

## 3. Engineering & Hygiene Rules

1. **Line Endings (`.gitattributes`):** All text, code, `.dsl`, `.md`, and `.sh` files use **pure LF** (`\n`). Only Windows scripts (`.ps1`, `.bat`, `.cmd`) use CRLF. Run `git diff --check` before committing.
2. **Zero Warnings:** `.NET` projects enforce `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, and `KernelDsl.SourceGenerator` enforces `<EnforceExtendedAnalyzerRules>true</EnforceExtendedAnalyzerRules>`. Any new diagnostic code (`KDSLxxx`) must be declared as a `static readonly DiagnosticDescriptor` and registered in `AnalyzerReleases.Unshipped.md`.
3. **Planted-Failure Discipline:** Every new semantic rule or build gate must ship with at least one **planted-failure test** proving the gate actually fails when violated (see [`DSL_FIRST_GATES_GUIDE.md`](dsl_first_methodology/DSL_FIRST_GATES_GUIDE.md)).
4. **Stay Native per Lane:** Never introduce Java or Python dependencies into `.NET` examples/toolchains, and never instruct end users in `dsl_first_methodology/` to run contributor-only `tools/check_*_grammar.py` scripts.
5. **Fix at the Source:** Never hand-edit generated preview artifacts (`generated-preview/`, `dist/`) — fix the model or the emitter and regenerate cleanly.

---

## 4. Building a Contributor Guide for Your Own DSL-First Product

If you are building a product or framework *using* DSL-First (for example, a Java or `.NET` test framework like `tafbase`), keep **Product Consumers (S1)** and **Product Contributors (S2)** strictly separate:

- **Consumers** install a published release artifact (`.jar`, `.nupkg`, wheel) and report bugs/features in your issue tracker — they never clone `dsl-first` or GAKS, never install skills, and never build from `.dsl` models.
- **Contributors** get a single-repo checkout with pinned/vendored `dsl_first_methodology/` and GAKS snapshots, a `CONTRIBUTING.md`, and a cross-platform `doctor` check.

See [`dsl_first_methodology/DSL_FIRST_CHECKPOINTS_GUIDE.md` §5.1](dsl_first_methodology/DSL_FIRST_CHECKPOINTS_GUIDE.md#51-consumer-vs-contributor-packaging-template-stop-3-deliverable) for the ready-to-use template.

---

## 5. Pull Request Checklist

- [ ] Scope is focused; generated artifacts (if committed) match a fresh regeneration byte-for-byte.
- [ ] All relevant lane checks pass locally (`check_kernel_grammar.py` / `check_all_grammars.py`, `dotnet test`, `mvn verify`, etc.).
- [ ] Every new semantic rule or gate has a planted-failure test.
- [ ] `git diff --check` reports zero whitespace or line-ending issues.
- [ ] Docs and `README.md` links/anchors remain valid.
