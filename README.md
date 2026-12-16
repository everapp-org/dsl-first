# DSL-First Methodology

[![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)
[![PRs Welcome](https://img.shields.io/badge/PRs-welcome-brightgreen.svg)](#contributing)
[![Examples](https://img.shields.io/badge/Runnable_Examples-Java%2C%20C%23%2C%20Python%20%26%20Clojure-orange.svg)](examples/)

**Welcome to the home of DSL-First Development — AI-assisted modeling powered by deterministic meta-programming.**

In this methodology, your AI coding assistant does **not** write your entire codebase line by line. Instead, it distills your specification (or an existing codebase) into a small, formal **domain model** written in a **Domain-Specific Language (DSL)**. From there, **deterministic meta-programs** — compilers, AST-driven code generators, compile-time source generators, or schema-validated interpreters — take over and derive your application's backbone: domain types, state machines, workflow skeletons, test suites, build gates, and living documentation. The parts no model can capture — UI, step bodies, external integrations, custom algorithms — remain ordinary hand-written code that plugs into generated extension points.

Because a deterministic meta-program (not an LLM) performs the expansion, the code, tests, and docs are guaranteed to stay in sync — and regenerating them costs **milliseconds of CPU time instead of expensive, non-deterministic AI tokens**. **You don't need to know meta-programming, compilers, or how the machinery works to use it** — the included `dsl-first` skill drives it for you.

The same model also drives **test automation and QA**: the state machine yields transition coverage, the procedure model yields workflow tests, and the verification model produces living documentation — prose where each claim shows its current pass/fail verdict. See the [QA & Test Automation Guide](dsl_first_methodology/DSL_FIRST_QA_GUIDE.md).

> When code, tests, and docs are derived by meta-programs from one formal model, they cannot quietly stop agreeing with each other.

> ⭐ **If you find this methodology useful, please star this repo** — it helps others discover it!
>
> [![Star History Chart](https://api.star-history.com/svg?repos=everapp-org/dsl-first&type=Date)](https://star-history.com/#everapp-org/dsl-first&Date)

## Table of Contents

- [Who is this for?](#who-is-this-for)
- [The problem it solves](#the-problem-it-solves)
- [How it works](#how-it-works)
  - [Under the hood: deterministic meta-programming](#under-the-hood-deterministic-meta-programming)
- [Supported target languages & profiles](#supported-target-languages--profiles)
- [Getting started](#getting-started)
- [Pick one use case](#pick-one-use-case)
- [Project structure](#project-structure)
- [Documentation navigation](#documentation-navigation)
- [Contributing](#contributing)
- [License](#license)

## Who Is This For?

This methodology is designed for **developers using AI coding assistants** (Cursor, GitHub Copilot, Devin (Windsurf), Claude Code, etc.).

The core insight: AI assistants are dramatically more effective when they work from a **structured model** than from natural-language requirements alone. In the DSL-First methodology, the AI coding assistant turns your specification — or your existing codebase — into a small, readable model, written in the languages this methodology provides. That model becomes the single source of truth: the one place where the heart of the application is defined. The assistant then generates the application's backbone from it — code, tests, and documentation that agree with each other.

**You provide intent and review the results; the assistant authors and maintains the model.** You read it when you need to dig in, and edit it directly only when you want precise, hands-on control.

**It is also for the newcomer joining a legacy project.** Point the assistant at the existing code and it distils a small, readable model of the system: what it manages, the states things pass through, and the rules it enforces. Reading that model is a far shorter path into the project's internals than reading the code itself.

**Any host language.** Your app can be in C#, Java, Python, Clojure, Rust, TypeScript, or Go. Under the hood, each target uses the meta-programming style native to that ecosystem — compile-time code generation (e.g., Roslyn `IIncrementalGenerator`, `JavaPoet`) or data-hosted schema interpretation (e.g., Clojure EDN, YAML/TOML + AST gates) — but if you are just using the methodology, the assistant handles those mechanics for you.

## The Problem It Solves

In traditional development, the specification, the code, the tests, and the documentation are separate artifacts — they *will* drift apart over time. DSL-First removes that drift from the generated part of the application by producing the code, the tests, and the documentation **from one model**. The hand-written part remains ordinary code — but the backbone it plugs into can no longer lie.

## How It Works

```
  You provide:  a specification, or an existing codebase
        │
        ▼
  AI assistant  ──authors──►  formal model (M1 single source of truth)
        │                      │
        │                      ▼   deterministic meta-program (compiler / generator / interpreter)
        │             ┌────────┼─────────┐
        │             ▼        ▼          ▼
        │     core app code  tests       docs
        │             │        │          │
        └─────────────┴────────┴──────────┘
            you observe, and prompt for changes
```

### Under the Hood: Deterministic Meta-Programming

> **Casual user?** You can skip this section entirely — you never need to write a parser, generator, or compiler rule to use DSL-First. Copy `dsl_first_methodology/` into your project and talk to your assistant in plain language ([Getting Started](#getting-started)).

For engineers and architects who want to know what actually happens behind the scenes, DSL-First separates **probabilistic AI authoring** from **deterministic meta-programming** across four concrete mechanisms:

1. **Formal Metamodels (M2) & Models (M1).** The methodology defines five host-neutral metamodels — [`KERNEL_DSL`](dsl_first_methodology/KERNEL_DSL.md) (domain structure, state machines, operations, wirings), [`BEHAVIOR_DSL`](dsl_first_methodology/BEHAVIOR_DSL.md) (workflows), [`VERIFICATION_DSL`](dsl_first_methodology/VERIFICATION_DSL.md) (checkable claims), [`CATALOG_DSL`](dsl_first_methodology/CATALOG_DSL.md) (declaration tables), and [`TARGET_DSL`](dsl_first_methodology/TARGET_DSL.md) (platform bindings). Your project's `.dsl`, `.yaml`, `.toml`, or `.edn` files are **M1 instances** validated against an EBNF grammar or schema.
2. **Grammar-Hosted Meta-Programming (Compile-Time / AOT Code Generation).** In statically typed ecosystems, a meta-program runs a classic compiler pipeline: *lexer/parser → immutable typed AST → semantic validator (e.g. `KDSL001`–`KDSL031`, wildcard expansion, reachability & wiring type checks) → AST-driven code emitter*. Rather than fragile string templates, emitters construct typed syntax trees directly — such as Roslyn `SyntaxFactory` inside a `netstandard2.0` `IIncrementalGenerator` ([`dotnet/KernelDsl`](dotnet/KernelDsl/README.md)) or `ANTLR 4` + `JavaPoet` ([`java-antlr-minimal`](examples/java-antlr-minimal/README.md)) — producing source code, xUnit/NUnit/JUnit test suites, and Markdown/Mermaid docs during the normal build.
3. **Data-Hosted Meta-Programming (Homoiconic / Runtime Interpretation).** In dynamic or data-oriented ecosystems (Clojure EDN, Python TOML, or YAML-hosted Java/C#), the same M2 metamodel is carried as plain structured data validated by a schema and executed directly via multi-level interpreters or reflection — achieving zero-drift derivation with zero generated source files.
4. **Declarative Gates, Meta-Gates & Planted Failures.** Architectural and conformance rules are declared as data and enforced by static AST checks (`Roslyn`, `JavacTask`, Python `ast`). A **meta-gate** bidirectionally compares *declared gates ↔ implemented gates* so no check can silently disappear, and a **planted-failure** harness intentionally injects defects to prove every gate actually fails when violated.

Generated artifacts expose explicit extension boundaries (`partial` classes/methods, typed guard/action delegates, and thin contract layers) so hand-written code plugs into the generated backbone cleanly and never edits generated files.

### What gets generated — and what doesn't

The model produces your application's **backbone**:

* **Domain classes** — the things your application manages (orders, customers, payments), with their fields and construction.
* **State rules** — the states each thing can be in, and which changes are allowed. An order that was refunded cannot be shipped again, and the generated code physically refuses to do it.
* **Validation rules and events** — the checks the model declares, and the notifications sent when something changes state.
* **The operations the application offers** — what other code (or other systems) can ask it to do.
* **Workflow skeletons** — the step-by-step procedures: which steps run, in what order, which run side by side, and what happens when a step fails.
* **Tests** — derived from the same model, so they check exactly what the code enforces.
* **Documentation** — the vocabulary, the state diagrams, the reference of operations.

The rest is written as ordinary code that plugs into that backbone:

* **The user interface** — screens, layout, look and feel. It calls the generated operations, but no model can describe how an app should feel.
* **The body of each step** — the model decides that "charge the customer" runs before "ship the order"; the code that actually charges the customer is ordinary code.
* **Connections to outside systems** — payment providers, mail servers, other services.
* **The genuinely clever parts** — pricing logic, matching, optimization. Algorithms are written, not modeled.

The boundary between the two moves in one direction: when a hand-written pattern repeats often enough, it gets promoted into the model. The generated share grows as the project matures.

## Supported Target Languages & Profiles

The DSL-First modeling languages (`KERNEL_DSL`, `BEHAVIOR_DSL`, `VERIFICATION_DSL`, `CATALOG_DSL`) define a **100% language-neutral model**. A **Target Profile** ([`TARGET_DSL.md`](dsl_first_methodology/TARGET_DSL.md)) then binds that model to your target language, test runner, and static-analysis gates.

| Target Language | Status in Repo | Target Profile(s) in [`TARGET_DSL.md`](dsl_first_methodology/TARGET_DSL.md) | Binding(s) & Toolchain | Runnable Example(s) in [`examples/`](examples/) |
|---|---|---|---|---|
| **Java 21++ (17+)** | Target Profile + Runnable Examples | `java_21pp` | Grammar-hosted (`ANTLR 4` + `JavaPoet`) · Data-hosted (`SnakeYAML` + reflection + `JavacTask` AST gates) | [`java-antlr-minimal`](examples/java-antlr-minimal/README.md), [`java-yaml-gates`](examples/java-yaml-gates/README.md) |
| **C# 13 / .NET 10** | Production Compiler + 3 Target Profiles + Runnable Examples | `csharp_13_core`, `csharp_13_qa`, `csharp_13_win_compiler` | Pure .NET (zero Java): Full [`KernelDsl`](dotnet/KernelDsl/README.md) v1.3 compiler + `IIncrementalGenerator` + xUnit/NUnit test emitter · `Superpower`/`Pidgin`/`Farkle` + Roslyn `SyntaxFactory` · Data-hosted (`YamlDotNet` + Roslyn AST gates) | [`dotnet/KernelDsl`](dotnet/KernelDsl/README.md), [`csharp-superpower-minimal`](examples/csharp-superpower-minimal/README.md), [`csharp-roslyn-sourcegen`](examples/csharp-roslyn-sourcegen/README.md), [`csharp-yaml-gates`](examples/csharp-yaml-gates/README.md) |
| **Python 3.12+** | Target Profile + Runnable Example | `python_312` | Data-hosted (`tomllib` + `importlib` + `ast` gates) · Cross-language `Lark` EBNF checker | [`python-toml-gates`](examples/python-toml-gates/README.md), [`tools/check_all_grammars.py`](tools/check_all_grammars.py) |
| **Clojure** | Runnable Examples | *(Data-hosted EDN)* | Data-hosted (`EDN` + `malli` schema + multi-level runtime interpreters) | [`clojure-edn-minimal`](examples/clojure-edn-minimal/README.md), [`clojure-edn-contexts`](examples/clojure-edn-contexts/README.md) |
| **Rust 1.96+** | Target Profile + Rosetta Stone | `rust_196` | `serde` / `schemars` / proc-macros + `cargo test` + `clippy -D warnings` | Specified in [`TARGET_DSL.md` §5.6](dsl_first_methodology/TARGET_DSL.md) |
| **TypeScript 5.6+** | Target Profile + Rosetta Stone | `ts_pwtest` | `tsc --strict` + `@playwright/test` (`test.extend<T>()`) | Specified in [`TARGET_DSL.md` §5.4](dsl_first_methodology/TARGET_DSL.md) |
| **JavaScript ESM** | Target Profile + Rosetta Stone | `js_esm_pwtest` | Node 22+ ESM + JSDoc `@ts-check` + `@playwright/test` | Specified in [`TARGET_DSL.md` §5.5](dsl_first_methodology/TARGET_DSL.md) |
| **Go / Kotlin** | *Planned / Contributor Target* | — | Go (`ANTLR 4` / `Participle` + `jennifer`) · Kotlin (`ANTLR 4` + `KotlinPoet`) | Listed in [`Methodology Guide` §12.2](dsl_first_methodology/DSL_FIRST_METHODOLOGY_GUIDE.md#122-technology-options) & [Contributing](#contributing) |
| **Any other language (*Bring Your Own Target*)** | **Supported via Custom Profile** | `target <your_lang> { ... }` ([`TARGET_DSL.md` §5.7](dsl_first_methodology/TARGET_DSL.md)) | **Path A:** Cross-language **Python (`Lark`) / Java / C# emitter** generating target source · **Path B:** Native YAML/JSON/TOML **data-hosted interpreter** · **Path C:** Native **AST code builder** | See [`TARGET_DSL.md` §5.7](dsl_first_methodology/TARGET_DSL.md) |

> **Target any language — even one not listed above.** Because the domain models (`*.dsl`, `*.yaml`, `*.toml`, `*.edn`) contain zero host-language syntax, you can apply DSL-First to **C++, Swift, Dart, PHP, Ruby, Elixir, Scala, or Zig** immediately: either use a **Python (`Lark`) emitter** (or Java/C# generator) to parse the `.dsl` files and emit target code, or read a YAML/JSON/TOML model with your language's standard reader and run the cross-language gates in Python. See [`TARGET_DSL.md` §5.7 — Bring Your Own Target Language](dsl_first_methodology/TARGET_DSL.md).

## Getting Started

No long reading list, and no methodology jargon to memorize. Copy **one folder** into your project; its [`SKILL.md`](dsl_first_methodology/SKILL.md) teaches your AI coding assistant when to interview you, which DSL specifications to load on demand, and when to pause with visual architecture diagrams and technical telemetry reports.

### Step 1 — Copy the `dsl_first_methodology` folder into your project

Drop the [`dsl_first_methodology/`](dsl_first_methodology/) folder into your project — either as an agent skill (so your assistant discovers [`SKILL.md`](dsl_first_methodology/SKILL.md) automatically) or at the project root:

**Linux / macOS (bash):**

```bash
# Option A: Install as an auto-discovered skill (Claude Code, Codex, Antigravity, Cursor)
mkdir -p .agents/skills
cp -r path/to/dsl-first/dsl_first_methodology .agents/skills/dsl-first

# Option B: Copy the folder directly into your project root
cp -r path/to/dsl-first/dsl_first_methodology ./dsl_first_methodology
```

**Windows (PowerShell):**

```powershell
# Option A: Install as an auto-discovered skill (Claude Code, Codex, Antigravity, Cursor)
New-Item -ItemType Directory -Force .agents\skills | Out-Null
Copy-Item -Recurse path\to\dsl-first\dsl_first_methodology .agents\skills\dsl-first

# Option B: Copy the folder directly into your project root
Copy-Item -Recurse path\to\dsl-first\dsl_first_methodology .\dsl_first_methodology
```

You do not need to read the files inside the folder — [`SKILL.md`](dsl_first_methodology/SKILL.md) routes your assistant to the right specification only when needed:
* [`SKILL.md`](dsl_first_methodology/SKILL.md) — **The entry point.** Teaches the assistant how to run the methodology, enforce product-vs-example boundaries, and pause at the four checkpoints without requiring you to write technical prompts.
* [`DSL_FIRST_CHECKPOINTS_GUIDE.md`](dsl_first_methodology/DSL_FIRST_CHECKPOINTS_GUIDE.md) — Defines the **four review checkpoints**: the evolving **visual architecture floorplan** (saying what each part *actually does today*), the **measured technical telemetry report** (tools, languages, and LoC breakdown), and the LLM self-reflection check.
* [`DSL_FIRST_METHODOLOGY_GUIDE.md`](dsl_first_methodology/DSL_FIRST_METHODOLOGY_GUIDE.md) — The complete workflow reference (grammar-hosted and data-hosted bindings, derivation vs. conformance).
* [`KERNEL_DSL.md`](dsl_first_methodology/KERNEL_DSL.md), [`BEHAVIOR_DSL.md`](dsl_first_methodology/BEHAVIOR_DSL.md), [`VERIFICATION_DSL.md`](dsl_first_methodology/VERIFICATION_DSL.md), [`CATALOG_DSL.md`](dsl_first_methodology/CATALOG_DSL.md), [`TARGET_DSL.md`](dsl_first_methodology/TARGET_DSL.md) — The five modeling languages (what your app **manages**, what it **does** step by step, what claims must **hold**, **declaration tables**, and **target language profiles**).
* [`DSL_FIRST_QA_GUIDE.md`](dsl_first_methodology/DSL_FIRST_QA_GUIDE.md) & [`DSL_FIRST_GATES_GUIDE.md`](dsl_first_methodology/DSL_FIRST_GATES_GUIDE.md) — How to apply the models to test automation, living documentation, and build gates (ratchets, baselines, planted failures).

### Step 2 — Talk to your assistant in plain language

Because [`SKILL.md`](dsl_first_methodology/SKILL.md) carries the methodology rules, you can talk about **your software and its specification** in everyday terms:

| What you want to do | What to say to your assistant |
|---|---|
| **Start from an idea (Clarify specification & visual blueprint first)** | *"Use the `dsl-first` skill. Interview me one question at a time about the software I want to build so we can write a clear specification and a visual blueprint diagram before any code is written."* |
| **Build the software with review checkpoints (Recommended)** | *"Build this software using the `dsl-first` skill. Pause at the 4 checkpoints to show me the visual architecture diagram, the technical report (tools, languages, lines of code), and your self-reflection check."* |
| **Build in one pass (YOLO, with full report at the end)** | *"Build this software using the `dsl-first` skill in one pass without stopping, and finish with the visual architecture diagram, the technical report of tools/languages/LoC, and the self-reflection check."* |
| **Extend, add a programming language, or change an existing project** | *"Using the `dsl-first` skill, run the Stop 4 pre-flight check before writing code: show me on the architecture diagram what part of the product this changes, the current technical report, and any issues in existing code before copying it."* |
| **Audit an existing codebase or AI session** | *"Using the `dsl-first` skill, audit this repository and give me the visual architecture floorplan (what each part actually does today), the measured technical report (tools, languages, LoC), and any red flags."* |
| **Relay questions to stakeholders (when you can't answer on the spot)** | *"I'm relaying to stakeholders — instead of interviewing me live, give me a grouped list of the open product questions, each with why it matters and your recommended default."* |

## Pick One Use Case

You do not need all six files, and you do not need to read any of them. **Each file can be used alone, and each starts with a TL;DR** that gives the prompts. Pick the row that is your case, copy its file into your project, and give the assistant the prompt from the TL;DR of that file.

| you want to | copy this file | example that runs |
|---|---|---|
| build a new application from an idea or a specification | [`DSL_FIRST_METHODOLOGY_GUIDE.md`](dsl_first_methodology/DSL_FIRST_METHODOLOGY_GUIDE.md) + [`KERNEL_DSL.md`](dsl_first_methodology/KERNEL_DSL.md) | [`java-antlr-minimal`](examples/java-antlr-minimal/README.md), [`csharp-superpower-minimal`](examples/csharp-superpower-minimal/README.md), [`csharp-roslyn-sourcegen`](examples/csharp-roslyn-sourcegen/README.md), [`clojure-edn-minimal`](examples/clojure-edn-minimal/README.md) |
| get a short, readable model of a legacy codebase | [`KERNEL_DSL.md`](dsl_first_methodology/KERNEL_DSL.md) | — |
| model a step-by-step procedure, with its failure handling | [`BEHAVIOR_DSL.md`](dsl_first_methodology/BEHAVIOR_DSL.md) | — |
| get documentation where each claim shows PASS or FAIL | [`VERIFICATION_DSL.md`](dsl_first_methodology/VERIFICATION_DSL.md) | — |
| generate tests for an existing system | [`DSL_FIRST_QA_GUIDE.md`](dsl_first_methodology/DSL_FIRST_QA_GUIDE.md) | — |
| know that a green test suite can fail | [`DSL_FIRST_QA_GUIDE.md`](dsl_first_methodology/DSL_FIRST_QA_GUIDE.md), §13 only | [`python-toml-gates`](examples/python-toml-gates/README.md), [`java-yaml-gates`](examples/java-yaml-gates/README.md), [`csharp-yaml-gates`](examples/csharp-yaml-gates/README.md) |
| add a rule to an old project, and not break the build | [`DSL_FIRST_GATES_GUIDE.md`](dsl_first_methodology/DSL_FIRST_GATES_GUIDE.md) | [`python-toml-gates`](examples/python-toml-gates/README.md), [`java-yaml-gates`](examples/java-yaml-gates/README.md), [`csharp-yaml-gates`](examples/csharp-yaml-gates/README.md) |
| stop defects in the joins between operations | [`KERNEL_DSL.md`](dsl_first_methodology/KERNEL_DSL.md), §3.8 | [`python-toml-gates`](examples/python-toml-gates/README.md), [`java-yaml-gates`](examples/java-yaml-gates/README.md), [`csharp-yaml-gates`](examples/csharp-yaml-gates/README.md) |
| make visible what is promised and not built | [`KERNEL_DSL.md`](dsl_first_methodology/KERNEL_DSL.md), §3.7 | [`python-toml-gates`](examples/python-toml-gates/README.md), [`java-yaml-gates`](examples/java-yaml-gates/README.md), [`csharp-yaml-gates`](examples/csharp-yaml-gates/README.md) |
| review AI progress with a visual architecture floorplan, LoC telemetry, and LLM red-flag checks | [`DSL_FIRST_CHECKPOINTS_GUIDE.md`](dsl_first_methodology/DSL_FIRST_CHECKPOINTS_GUIDE.md) | — |
| apply all of it | all methodology files, as in [Getting started](#getting-started) | — |

A dash means that this repository has no runnable example for that case yet.

## Project Structure

```
dsl-first/
├── README.md
├── CONTRIBUTING.md                 # contributor guide: lane prerequisites, verification commands, PR checklist
├── dsl_first_methodology/          # THE METHODOLOGY — copy this one folder into your project
│   ├── SKILL.md                    #   the entry-point skill: teaches your assistant the workflow & checkpoints
│   ├── KERNEL_DSL.md               #   the language for what your app manages
│   ├── BEHAVIOR_DSL.md             #   the language for what your app does, step by step
│   ├── VERIFICATION_DSL.md         #   the language for what must hold — and living documentation
│   ├── CATALOG_DSL.md              #   the language for declaration tables, bind rules, and formats
│   ├── TARGET_DSL.md               #   the language for target language profiles and @concept mappings
│   ├── DSL_FIRST_METHODOLOGY_GUIDE.md  #   the instructions your assistant follows
│   ├── DSL_FIRST_QA_GUIDE.md       #   how to apply the DSLs to test automation and QA
│   ├── DSL_FIRST_GATES_GUIDE.md    #   how to keep model and code honest: declared gates, ratchets, planted failures
│   └── DSL_FIRST_CHECKPOINTS_GUIDE.md  #   4 review stops: visual architecture floorplan, LoC telemetry, LLM red flags
├── in_depth_docs/                  # for the curious: why it works, when not to use it
├── tools/                          # for contributors only: EBNF grammar gates for all five DSL specs
├── dotnet/
│   └── KernelDsl/                  # FIRST-CLASS .NET TOOLCHAIN: full Kernel DSL v1.3 compiler, Roslyn IIncrementalGenerator, CLI & xUnit/NUnit test generator (zero Java)
└── examples/                       # runnable examples — from minimal to advanced
    ├── java-antlr-minimal/         # Java: the model is a text file; the code is generated from it
    ├── csharp-superpower-minimal/  # C# / .NET: pure-.NET Superpower parser + Roslyn codegen (zero Java)
    ├── csharp-roslyn-sourcegen/    # C# / .NET: in-compiler Roslyn IIncrementalGenerator + Windows/Unix OS guards
    ├── clojure-edn-minimal/        # Clojure: the model is plain data; nothing is generated
    ├── clojure-edn-contexts/       # Clojure advanced: multi-level interpreters, composition, status-gated wiring
    ├── python-toml-gates/          # Python: the model is TOML; ten declared gates, each proven able to fail
    ├── java-yaml-gates/            # Java: the same application and gates; the model is YAML, wired by reflection
    ├── csharp-yaml-gates/          # C# / .NET: the same application and gates; YAML + reflection + Roslyn AST gates
    └── kernel-dsl-v1.3/            # Kernel DSL v1.3 model files — compiled by dotnet/KernelDsl and validated by tools/check_kernel_grammar.py
```

## Documentation Navigation

### The Methodology (`dsl_first_methodology/`)
* [DSL-First Skill (`SKILL.md`)](dsl_first_methodology/SKILL.md) — The agent skill entry point: teaches your AI coding assistant when to interview you, how to separate product from specimen/transport strata, which DSL specification to load on demand, and how to report at the four visual floorplan checkpoints.
* [Kernel DSL Specification v1.3](dsl_first_methodology/KERNEL_DSL.md) — The language for describing what an application **manages**: the things it keeps track of, the states each can be in, and which state changes are allowed. Since v1.2 also: what each operation receives and returns, what is declared and not built yet, and the joins between operations. Since v1.3 also: the initial and final states, the value of each state, the field that holds the state, and a wildcard source `*`.
* [Behavior DSL Specification v1.0](dsl_first_methodology/BEHAVIOR_DSL.md) — The language for describing what an application **does**: its procedures, step by step, including which steps may run side by side and what happens when a step fails. It is a separate language because describing a process needs different building blocks than describing things and their states.
* [Verification DSL Specification v1.0](dsl_first_methodology/VERIFICATION_DSL.md) — The language for describing what must **hold**: the checkable claims an application makes about itself, and the **living documentation** derived from them — prose that renders each claim with its current pass/fail verdict. It is a separate language because asserting on a result is foreign to describing things or procedures.
* [Catalog DSL Specification v0.1 (proposal)](dsl_first_methodology/CATALOG_DSL.md) — The language for **declaration tables** — typed rows of named things (element catalogs, config keys, device matrices, suite manifests), plus `bind` selection rules and `format` name-grammars that generate renderer+parser pairs.
* [Target Profile Specification v0.1](dsl_first_methodology/TARGET_DSL.md) — The platform-binding specification that maps a platform-independent DSL model to concrete host languages (Rust, Java 21++, C# 13 / .NET 10, Python 3.12, TypeScript, JavaScript ESM), runners (`cargo test`, `JUnit 5`, `NUnit 4`, `xUnit`, `pytest`, `@playwright/test`), drivers (`Axum`, `Playwright`, `Selenium`), compile-time tooling (`clippy`, `rustfmt`, JSpecify, Error Prone, NullAway, Roslyn analyzers, `tsc`, `mypy`), and GAKS `@concept` ontologies.
* [Case study: qa-tafBase](in_depth_docs/case-study-qa-tafbase.md) — The field report motivating the Catalog DSL proposal — a 91.5k-line test framework where declaration tables were the largest modeling surface the stock trio didn't cover.
* [DSL-First Methodology Guide](dsl_first_methodology/DSL_FIRST_METHODOLOGY_GUIDE.md) — The instructions the assistant follows from start to finish: checking your input, interviewing you when needed, writing the model, and producing the code, tests, and docs from it.
* [DSL-First QA & Test Automation Guide](dsl_first_methodology/DSL_FIRST_QA_GUIDE.md) — How to apply the three DSL languages to QA work: extracting testable specifications from existing code, generating test suites (Gherkin, step definitions, data factories), and producing living documentation with live verdicts. Covers both grammar-hosted (Java) and data-hosted (Clojure) bindings.
* [DSL-First Gates Guide](dsl_first_methodology/DSL_FIRST_GATES_GUIDE.md) — How the rules that hold a model and its code together are themselves declared, introduced without breaking the build (ratchets), and proven able to fail (planted failures). Also: declaring the joins between operations, declaring what is not built, and a vocabulary that the build enforces. Language-neutral, with Python, Java, and C# / .NET bindings, each with a runnable example.
* [DSL-First Checkpoints & Architecture Floorplan Guide](dsl_first_methodology/DSL_FIRST_CHECKPOINTS_GUIDE.md) — Four concise review stops across Phases 0–6 where the assistant outputs a visual architecture floorplan (grouped by stratum, with plain-English *"what it does today"* labels), measured technical telemetry (tools, languages, LoC, and AST-driven vs. literal-string generator ratios), and a self-reflection card to catch subpar LLM shortcuts early.

### Examples (`examples/`) — from minimal to advanced, all runnable

* [`java-antlr-minimal`](examples/java-antlr-minimal/README.md) — **Java**: the model is a small text file with its own syntax; a parser reads it and the Java code is generated from it. The generated code is committed, so you can read it without building anything.
* [`csharp-superpower-minimal`](examples/csharp-superpower-minimal/README.md) — **C# / .NET (zero Java)**: the same text DSL parsed natively in C# via **Superpower**, with C# code derived via Roslyn (`SyntaxFactory`). The generated `.cs` files are committed, so you can read them without building anything.
* [`csharp-roslyn-sourcegen`](examples/csharp-roslyn-sourcegen/README.md) — **C# / .NET, compile-time Roslyn Source Generator**: `KernelDslIncrementalGenerator` (`IIncrementalGenerator`) reads `<AdditionalFiles Include="model/domain.dsl" />` inside `csc` during `dotnet build`, emits partial C# domain types via Roslyn `SyntaxFactory`, and demonstrates `[SupportedOSPlatform("windows")]` (`CA1416`) for Windows-first + Linux/macOS portability.
* [`clojure-edn-minimal`](examples/clojure-edn-minimal/README.md) — **Clojure**: the model is plain structured data; the program checks it against a schema and runs it directly. Nothing is generated.
* [`clojure-edn-contexts`](examples/clojure-edn-contexts/README.md) — **Clojure advanced**: multi-level interpretation, `requiring-resolve` dispatch, status-gated wiring, and composition/leasing. Demonstrates techniques extracted from a production codebase, with zero project-specific dependencies.

* [`python-toml-gates`](examples/python-toml-gates/README.md) — **Python**: the model is TOML read with the standard library; an interpreter wires the application from it. Ten gates are declared as data, and a harness puts 14 defects back to prove that each gate fires. No dependency to install.
* [`java-yaml-gates`](examples/java-yaml-gates/README.md) — **Java, data-hosted**: the same application, model and ten gates as the Python example. The model is YAML, an interpreter wires it by reflection, and `mvn verify` runs the gates and 15 planted failures. One run-time dependency (SnakeYAML).
* [`csharp-yaml-gates`](examples/csharp-yaml-gates/README.md) — **C# / .NET, data-hosted**: the same application, model and ten gates in C# 13 / .NET 10. The model is YAML (YamlDotNet), an interpreter wires it by reflection, Roslyn `CSharpSyntaxTree.ParseText` checks the single registration site without compiling, and `dotnet test` runs the gates and 15 planted failures.

### In-Depth Docs (`in_depth_docs/`) — for those peeking into internals
* [The Manifesto](in_depth_docs/manifesto.md) — Why this methodology exists: the problem of code, tests, and docs drifting apart, and the belief behind the fix.
* [Core Concepts](in_depth_docs/core_concepts.md) — A walkthrough of the machinery: how a model becomes code, tests, and documentation.
* [AI Synergy](in_depth_docs/ai_synergy.md) — Why an AI assistant produces better results writing a small model than writing a whole codebase.
* [Tradeoffs](in_depth_docs/tradeoffs.md) — An honest list of when this methodology pays off and when it is not worth the cost.
* [Case study: Provider Integration Is a Domain, Not a Grammar](in_depth_docs/case-study-provider-integration.md) — A worked example of a real design decision: when a new concern needs its own language, and when it does not.
* [Case study: Context Interpreters — Techniques vs. Code](in_depth_docs/case-study-context-interpreters.md) — How generic interpreter techniques (multi-level interpretation, `requiring-resolve` dispatch, status-gated wiring, composition/leasing) were extracted from a production Clojure codebase into a self-contained example, and why the interpreters themselves don't belong in the methodology distribution.

## Contributing

See **[CONTRIBUTING.md](CONTRIBUTING.md)** for full setup instructions, per-lane verification commands (specs, `.NET`, Java, Python, Clojure), line-ending/zero-warning rules, and the Consumer-vs-Contributor packaging template for products built with DSL-First.

We are looking for implementers to contribute guides and examples for:
- Python, grammar-hosted (`Lark`, `astor`) — a data-hosted Python example exists: [`python-toml-gates`](examples/python-toml-gates/README.md)
- Java, data-hosted with Jackson, ArchUnit or Gradle — [`java-yaml-gates`](examples/java-yaml-gates/README.md) uses SnakeYAML, the parser of the JDK compiler and Maven; the alternatives in the bindings table of the [Gates Guide](dsl_first_methodology/DSL_FIRST_GATES_GUIDE.md) §13 are not run
- TypeScript (`ts-morph`)
- Go (`jennifer`)

If you change any of the five DSL specifications (`KERNEL_DSL.md`, `BEHAVIOR_DSL.md`, `VERIFICATION_DSL.md`, `CATALOG_DSL.md`, `TARGET_DSL.md`), run `python3 tools/check_kernel_grammar.py` and `python3 tools/check_all_grammars.py` (on Windows use `python` or `py` instead of `python3`; both scripts need `pip install lark`). They build parsers directly from the EBNF blocks in the specifications and validate every example plus planted failures. The workflow `.github/workflows/check.yml` runs both checks on each pull request. Nobody needs these tools to *use* the methodology.

See an issue or want to contribute? Open a PR!

## License

This project is licensed under the [Apache License 2.0](LICENSE).
