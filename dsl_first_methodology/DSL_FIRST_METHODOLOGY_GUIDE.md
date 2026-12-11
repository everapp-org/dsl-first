# DSL-First Development — Methodology Guide

> **A methodology for building maintainable software: the domain is captured in a model, written using the small, domain-specific languages this methodology provides, and the code, tests, and documentation are all derived from that model.**

**Version**: 1.2  
**Who reads this document**: the **AI coding assistant** — this guide is the specification it follows to apply DSL-First. You can read it too, but you don't have to.  
**Who the methodology is for**: developers at every level, from interns to architects.  
**Prerequisites to use it**: **none.** You don't need to know how it works to get a working app out. Everything below is the internals — read it if you're curious, or just hand the methodology files to your assistant and ask.

> **Origin**: Part of the [DSL-First Methodology](https://github.com/everapp-org/dsl-first) open-source project.  
> **License**: Apache 2.0 — see [LICENSE](../LICENSE)

---

## TL;DR — pick one use case and apply it

**Prerequisites: none.** Each row can be done alone, with the files it names. You do not need to read this guide: your AI coding assistant does. Copy the files of the row into your project and say the sentence.

| you want to | files the assistant needs | say to the assistant |
|---|---|---|
| build a new application from an idea | this guide + `KERNEL_DSL.md` + [`DSL_FIRST_CHECKPOINTS_GUIDE.md`](DSL_FIRST_CHECKPOINTS_GUIDE.md) | *"Interview me about the software I want to build to produce a specification and visual blueprint first, then build it using the DSL-First methodology, pausing at the 4 checkpoints in DSL_FIRST_CHECKPOINTS_GUIDE.md."* (§3.1) |
| get a readable model of existing code | `KERNEL_DSL.md` | *"Inspect this codebase, explain what it manages and the rules it enforces, and write the Kernel DSL model that it implements. List what you could not decide."* |
| add one feature or language with no drift | this guide + `KERNEL_DSL.md` + [`DSL_FIRST_CHECKPOINTS_GUIDE.md`](DSL_FIRST_CHECKPOINTS_GUIDE.md) | *"Before writing code, run Stop 4 of DSL_FIRST_CHECKPOINTS_GUIDE.md to show what part of the product this changes on the architecture diagram, then update the model and regenerate."* (§3.1.3, §3.2) |
| model a step-by-step procedure | `BEHAVIOR_DSL.md` | *"Write a Behavior DSL model of this procedure."* |
| get documentation with PASS/FAIL verdicts | `VERIFICATION_DSL.md` | *"Write the checks for these criteria, and a page that links each claim to its check."* |
| generate a test suite from a model | `DSL_FIRST_QA_GUIDE.md` | pick a row of the TL;DR of that guide |
| keep the model and hand-written code in agreement | `DSL_FIRST_GATES_GUIDE.md` | pick a row of the TL;DR of that guide |
| review AI progress at each phase with a visual floorplan & LoC telemetry | [`DSL_FIRST_CHECKPOINTS_GUIDE.md`](DSL_FIRST_CHECKPOINTS_GUIDE.md) | *"Pause at the 4 stops in DSL_FIRST_CHECKPOINTS_GUIDE.md with the Visual Floorplan, Telemetry Table, and Self-Reflection Card."* (§3.1.3) |
| decide what to model and what to write by hand | this guide | read §3.4, which is two pages |
| choose between a text DSL and a data model | this guide | read §2.5, which is one page |

**The method in five lines.**

1. The **model** is the one place where the application is defined. The assistant writes it. You review it.
2. Code, tests and documentation are **derived** from the model by an ordinary program, the same way each time.
3. What a model cannot express (the user interface, the body of a step, a connection to another system) is written **by hand**, and plugs into the derived part.
4. Where hand-written code must agree with the model, a **gate** compares the two and stops the build.
5. To change behavior, change the model, never the derived output.

Each of the six methodology files has a TL;DR of its own, and each can be used alone.

---

## Table of Contents

1. [Introduction](#1-introduction)
2. [Core Concepts](#2-core-concepts)
   - 2.4 [DSL Families: Multiple DSLs, One Toolchain](#24-dsl-families-multiple-dsls-one-toolchain)
   - 2.5 [Two Bindings: Grammar-Hosted and Data-Hosted](#25-two-bindings-grammar-hosted-and-data-hosted)
3. [The Methodology](#3-the-methodology)
   - 3.1.1 [Phase 0 — The intake gate (auto-interview / question list)](#311-phase-0--the-intake-gate-the-assistants-job)
   - 3.1.2 [Closing the loop — derive, run the tests, fix at the source](#312-closing-the-loop--derive-run-the-tests-fix-at-the-source)
   - 3.5 [Two Modes of Governance: Derivation and Conformance](#35-two-modes-of-governance-derivation-and-conformance)
   - 3.6 [Gate Discipline: Keeping Conformance Honest](#36-gate-discipline-keeping-conformance-honest)
4. [DSL Design Patterns](#4-dsl-design-patterns)
5. [Deriving Artifacts](#5-deriving-artifacts)
6. [Implementation Workflow](#6-implementation-workflow)
7. [Testing Strategy](#7-testing-strategy)
8. [Build Integration](#8-build-integration)
9. [Evolution & Versioning](#9-evolution--versioning)
10. [Anti-Patterns](#10-anti-patterns)
11. [Case Study: jCrew](#11-case-study-jcrew)
12. [Quick Reference](#12-quick-reference)

---

## 1. Introduction

### 1.1 What is DSL-First Development?

**DSL-First Development** has one core move: the domain is captured in a **model**, expressed using one or more of the small, domain-specific languages this methodology provides (the Kernel DSL, the Behavior DSL, and the Verification DSL). Everything else — the code, the tests, the documentation — is then *derived* from that model.

- **The language** is a *domain-specific language (DSL)* — a small notation tailored to one domain (a state machine, a provider catalog, a workflow), not a general-purpose programming language.
- **The model** is what's written in that language: the actual files (e.g. `domain.dsl` or `domain.edn`). The model is the **single source of truth** — the one artifact authored directly (by the assistant; see below).
- **The code, tests, and documentation are derived** from the model — generated by a meta-program (grammar-hosted) or interpreted from the data (data-hosted). Because they all flow from the one source, they cannot drift out of sync with it or with each other.

This inverts the traditional approach, where code is written first and the documentation — if any — follows it and rots.

> A note on the word: **"DSL" names the *language*; "the model" is what you write in it.** People (and this guide) often say "the DSL" loosely to mean the model too. Where the difference matters, we say **language** vs **model**.

```
Traditional:  Requirements → Code → Documentation → Drift
DSL-First:    Spec / legacy → model (SSOT) → Generated code + tests + docs (always in sync)
              you provide      AI authors   AI derives; you observe
```

**Who writes the model.** In an AI-assisted workflow — the primary setting for this methodology — the **AI coding assistant authors and maintains the model** (writing it in the languages this methodology provides). You provide the intent (a written specification, or an existing/legacy repo to model) and review the outputs: the running app, the test results, the generated documentation. The model is the single source of truth you *read* when something needs deeper investigation, and *edit directly* only when you want surgical control. By default you drive changes in natural language and the assistant updates the model for you. You are the consumer of the SSOT; the assistant is its author.

### 1.2 When to Use DSL-First

**Good fit when:**
- Domain has repetitive structures (entities, state machines, configurations)
- Multiple artifacts must stay synchronized (code, tests, docs, schemas)
- Domain experts need to participate in modeling
- System will evolve significantly over time
- Team values consistency over flexibility

**Poor fit when:**
- One-off prototypes or throwaway code
- Highly dynamic domains with no stable structure
- Team lacks meta-programming experience
- Build time is extremely constrained

### 1.3 Benefits

| Benefit | Description |
|---------|-------------|
| **Consistency** | All artifacts generated from same source |
| **Correctness** | Generator encodes patterns once, applied everywhere |
| **Velocity** | Add new domain concepts in minutes, not hours |
| **Documentation** | The model *is* documentation; always current |
| **Refactoring Safety** | Change the model and re-derive; the compiler (or, data-hosted, your tests) catches what breaks |
| **Onboarding** | New developers read the model to understand the domain |

---

## 2. Core Concepts

### 2.1 Terminology

| Term | Definition | Example |
|------|------------|---------|
| **DSL** | Domain-Specific Language - a constrained language for a specific problem domain | SQL for databases, jCrew DSL for agent modeling |
| **Meta-program** | A program that operates on programs (generates, transforms, analyzes) | Code generators, compilers, linters |
| **Generator** | A meta-program that produces source code from a model | JavaPoet- or Roslyn-based class generator |
| **Grammar** | Formal specification of DSL syntax | ANTLR .g4 file, PEG grammar |
| **Parser** | Transforms a model's text into a structured representation (AST/parse tree) | ANTLR-generated parser |
| **Semantic Model** | In-memory representation of DSL concepts (domain model of the DSL itself) | `DomainDef`, `ModelDef`, `TransitionDef` classes |
| **Extractor/Visitor** | Traverses parse tree to build semantic model | ANTLR visitor pattern implementation |
| **Emitter** | Produces output artifacts from semantic model | Template engine, code builder (JavaPoet, Roslyn) |
| **Schema** | Validation rules for a *data-hosted* DSL (data, not text) — the counterpart of a Grammar | malli schema, `clojure.spec` |
| **Interpreter** | Walks the validated model and yields runtime values directly — the counterpart of a Generator, emitting no code | a Clojure function over the model |

> **Grammar**, **Parser**, **Extractor/Visitor**, and **Emitter** above are grammar-hosted machinery. A data-hosted binding replaces all four with a **Schema** plus an **Interpreter** and reads the model directly — there is no parser and usually no emitted code. See [§2.5](#25-two-bindings-grammar-hosted-and-data-hosted).

### 2.2 Architecture Layers

DSL-First has the same shape in both bindings (§2.5): a model flows through **validation** into **derivation** into **artifacts**. Only the middle differs — a parser + generator in the grammar-hosted binding, a schema + interpreter in the data-hosted one. Both pipelines are peers; pick the one your host language makes natural.

**Grammar-hosted pipeline** (Java, C#, Go — text DSL):

```
  MODEL FILES (domain.dsl)
        │  parse
        ▼
  GRAMMAR LAYER     — parser generator (ANTLR, PEG.js, Tree-sitter) → parser + lexer
        │  extract
        ▼
  EXTRACTION LAYER  — visitor / extractor → semantic model (in-memory)
        │  generate
        ▼
  GENERATION LAYER  — generators over the semantic model → source text
        │
        ▼
  ARTIFACTS         — source files, tests, JSON/YAML schemas, docs, diagrams
```

**Data-hosted pipeline** (Clojure, Lisp — the DSL *is* data):

```
  MODEL DATA (domain.edn)
        │  read  (edn/read-string — there is no parser)
        ▼
  SCHEMA LAYER      — malli / clojure.spec validates the data
        │  interpret  (or macro-expand)
        ▼
  DERIVATION LAYER  — functions walk the data → runtime registries & behaviour
        │                                        (or a macro emits code)
        ▼
  ARTIFACTS         — live state machines & registries, optional emitted code, docs, schemas
```

Both end in the same place: artifacts derived from one authoritative model. §5–§8 detail the grammar-hosted column; §5.3.4 and the [Clojure example](../examples/clojure-edn-minimal/README.md) give the data-hosted equivalents.

### 2.3 DDD Alignment

DSL-First Development complements Domain-Driven Design:

| DDD Concept | DSL-First Mapping |
|-------------|-------------------|
| **Ubiquitous Language** | The model's vocabulary = ubiquitous language |
| **Bounded Context** | Each model file = bounded context |
| **Aggregate** | A `model` or `entity` block |
| **Value Object** | A `value` or embedded type |
| **Domain Event** | An `emits` clause in transitions |
| **Repository** | Generated from the model's aggregate definitions |
| **Specification** | Validation rules in the model |

### 2.4 DSL Families: Multiple DSLs, One Toolchain

When a domain has **distinct modeling concerns** that don't fit a single metamodel cleanly, DSL-First naturally extends into a **DSL family** — a set of small, complementary languages that share a build toolchain but have independent metamodels.

#### The language-family architecture

```
┌─────────────────────────────────────────────────────────────────────┐
│                        DSL FAMILY                                   │
│                                                                     │
│   kernel.dsl                      behaviors.dsl                     │
│   (what things are:               (how things happen:               │
│    structure + lifecycle)          ordered/parallel steps)          │
│       │                                │                            │
│       ▼                                ▼                            │
│  KERNEL DSL                       BEHAVIOR DSL                       │
│  metamodel (M2)                   metamodel (M2)                     │
│       │                                │                            │
│       └────────────────┬───────────────┘                            │
│                        │                                            │
│              Shared build infrastructure                            │
│         (parser generator, semantic model, M2T pipeline)           │
└─────────────────────────────────────────────────────────────────────┘
```

Each DSL is a modeling language for *one concern*. Both share the same toolchain and compile in the same build step. A concern that maps onto the Kernel DSL's `model / fields` constructs is **not** a new family member — it is a *domain* written in the Kernel DSL (see the provider-integration case study).

#### Two grammars, one domain pattern

| Concern | Artifact | New grammar? | Why |
|---------|----------|-------------|-----|
| **Domain structure & lifecycle** | [KERNEL_DSL.md](KERNEL_DSL.md) | Yes — core grammar | The foundational metamodel: `Domain / Model / State / Transition` |
| **Behavior / procedure shape** | [BEHAVIOR_DSL.md](BEHAVIOR_DSL.md) | **Yes — distinct grammar** | Its `execution { }` block is a mini imperative language — assignment, `foreach`, `parallelForEach` — with no analog in the Kernel DSL's declarative world |
| **Checkable claims & living documentation** | [VERIFICATION_DSL.md](VERIFICATION_DSL.md) | **Yes — distinct grammar** | Its `check { given / when / expect }` block reuses the Behavior DSL's call-and-bind shape but adds an *expectation* matched against a result, yielding a four-way verdict — asserting on output has no analog in either sibling |
| **Declaration tables** | [CATALOG_DSL.md](CATALOG_DSL.md) *(v0.1 proposal)* | **Yes — distinct grammar** | Typed rows of named things that are data, not lifecycles — element catalogs, config keys, device matrices, suite manifests. `fields { name: TYPE }` cannot hold quoted locator values or dotted keys, and a sparse `(version × language)` matrix isn't a fields shape. Plus `bind` selection rules and `format` name-grammars. See the [qa-tafBase case study](../in_depth_docs/case-study-qa-tafbase.md) |
| **Target profile / platform binding** | [TARGET_DSL.md](TARGET_DSL.md) *(v0.1)* | **Yes — platform binding** | Binds the platform-independent model to a concrete host language version, runner, driver, compile-time tooling, complexity budget, and Tier 1 → Tier 2 concept mappings (`realize`, `prefer`, `avoid`) |
| **Provider integration** | [case study](../in_depth_docs/case-study-provider-integration.md) | **No — Kernel DSL domain** | `provider`, `protocolBinding`, `selectionPolicy` are all entities with fields; they map directly onto `model / fields`. Value is the three-layer discipline, not new syntax |

The Behavior DSL earns a separate metamodel because the *shape of a procedure* —
ordered steps, parallel iteration, error and concurrency policy — cannot be expressed
naturally in `fields / states / transitions`. Provider integration can, so it doesn't.

**Architects' framing:** a DSL family member is justified when the new concern has
concepts that cannot be expressed naturally in an existing grammar — not merely because
the concern is different, has its own vocabulary, or deserves its own file. Separate
files for separate concerns; separate **grammars** only when the metamodel genuinely
differs. The provider-integration case study walks through this exact judgement call.

#### When to introduce a new DSL

Add a DSL when you see a **repeated configuration or modeling pattern** that:

- Has its own distinct concepts (not expressible cleanly in existing DSLs without syntactic contortion)
- Generates a distinct category of artifacts
- Benefits from a dedicated grammar — i.e., domain experts can read and write it without programming

One model file per concern is a reasonable starting heuristic. Resist merging concerns into one grammar just to minimize file count.

#### Shared infrastructure

A DSL family shares one toolchain. In a **grammar-hosted** binding that is:
- **Parser generator** — one ANTLR project (or equivalent) with multiple grammar files
- **Semantic model** — each grammar has its own semantic model classes; they may cross-reference by name
- **Build orchestration** — a single entry point (e.g., `DslCodeGenerator.main`) that runs all grammars and all generators
- **Output directory conventions** — all generated artifacts share one `generated/` root

In a **data-hosted** binding the shared toolchain is one **schema registry + loader**: a single malli/spec registry validating every model file, and one `load!` that reads, validates, and assembles them all — same idea, no parsers. (In practice this scales well: one production agent runtime carries eight EDN model files on a single schema registry and one loader.)

### 2.5 Two Bindings: Grammar-Hosted and Data-Hosted

DSL-First is paradigm-agnostic. The metamodel — `Domain / Level / Model / State / Transition` — is the same everywhere; only the **carrier** of the DSL and the **mechanism** of derivation change with the host language. There are two bindings.

**Grammar-hosted** (Java, C#, Go, and most non-Lisp languages). The DSL is a text file with a concrete syntax defined by a grammar (ANTLR `.g4`, a PEG, …). A parser turns it into an AST / semantic model, and a generator emits source text (JavaPoet, Roslyn, etc.). → Worked examples: [Java + ANTLR](../examples/java-antlr-minimal/README.md), [C# / .NET + ANTLR + Roslyn](../examples/csharp-antlr-minimal/README.md).

**Data-hosted** (Clojure, Lisp, and other homoiconic languages). The DSL *is data* (EDN, maps). There is no grammar and no parser: you read the data, validate it against a **schema** (malli, `clojure.spec`), then derive by **interpreting** the data at runtime or **macro-expanding** it at compile time. No text-generation step. → Worked example: [Clojure (data, not grammar)](../examples/clojure-edn-minimal/README.md).

| | Grammar-hosted | Data-hosted |
|---|---|---|
| Carrier | text file | data literal (EDN) |
| "Grammar" | parser grammar (`.g4`) | schema (malli / spec) |
| Parse step | lexer + parser → AST | none (`read-string`) |
| Derivation | generator → source text | interpret, or macro-expand |

The choice is mostly dictated by your host language, not by taste. One correction to a common reading of the table: **data-hosted is not only for Lisps.** Any language that can read a data file and resolve a name to a callable at run time can host a data-hosted model — Python with TOML or JSON and `importlib`, Java with YAML or JSON and reflection, C# / .NET with YAML or JSON and `System.Reflection`. What a Lisp adds is that the model and the code share one syntax, which is a convenience and not a requirement. → Worked examples: [Python (TOML, standard library only)](../examples/python-toml-gates/README.md), [Java (YAML and reflection)](../examples/java-yaml-gates/README.md), and [C# / .NET (YAML, reflection, and Roslyn)](../examples/csharp-yaml-gates/README.md). **The model, the single-source-of-truth discipline, and the whole methodology apply to both** — only "how derivation works" differs. The rest of this guide is written for both bindings: where a section is necessarily concrete it shows the grammar-hosted form *and* its data-hosted counterpart (e.g. §2.2 pipelines, §5.3.4, §8.5), so neither is the default.

---

## 3. The Methodology

### 3.1 The DSL-First Workflow

The phases below are the work of *building and operating the DSL pipeline* — in an AI-assisted setting, the **assistant** does this, from the spec or legacy repo you give it. You read the outputs and steer in natural language. (This particular pipeline is the **grammar-hosted** binding; a data/homoiconic host like Clojure collapses Phases 2–4 into a schema plus interpretation — same phases, less machinery.)

The workflow opens with **Phase 0, an intake gate**: before any modeling, the assistant judges whether the input it was handed is actually enough to model from — and if it isn't, it goes and gets what's missing instead of guessing. This gate is part of the methodology, so it fires *automatically*; the user never has to know to ask for it (see [§3.1.1](#311-phase-0--the-intake-gate-the-assistants-job)).

```
┌──────────────────────────────────────────────────────────────────┐
│  PHASE 0: INTAKE — IS THE INPUT ENOUGH TO MODEL?   (gate)        │
│  ────────────────────────────────────────────────                │
│  • Assistant judges the spec / legacy repo, not the user         │
│  • Gaps: ask · question-list for messengers · or guess           │
│  • Guess → flag it out loud + ship a first iteration             │
│  • Never proceed on a HIDDEN assumption                          │
│  • Exit: zero *hidden* ambiguity, not zero ambiguity             │
└──────────────────────────────────────────────────────────────────┘
                              │
                              ▼
┌──────────────────────────────────────────────────────────────────┐
│  PHASE 1: DOMAIN ANALYSIS                                        │
│  ─────────────────────────                                       │
│  • Identify core domain concepts (nouns → entities)              │
│  • Identify behaviors (verbs → commands, events)                 │
│  • Identify states and transitions                               │
│  • Identify constraints and invariants                           │
│  • Output: Domain vocabulary list                                │
└──────────────────────────────────────────────────────────────────┘
                              │
                              ▼
┌──────────────────────────────────────────────────────────────────┐
│  PHASE 2: DSL DESIGN                                             │
│  ───────────────────                                             │
│  • Design grammar constructs for each concept                    │
│  • Balance expressiveness vs. simplicity                         │
│  • Validate with domain experts (can they read it?)              │
│  • Output: Grammar specification (.g4, .peg, etc.)               │
└──────────────────────────────────────────────────────────────────┘
                              │
                              ▼
┌──────────────────────────────────────────────────────────────────┐
│  PHASE 3: SEMANTIC MODEL                                         │
│  ───────────────────────                                         │
│  • Define classes representing DSL concepts                      │
│  • These are the "domain model of the DSL"                       │
│  • Implement extractor/visitor to populate model                 │
│  • Output: Semantic model classes + extractor                    │
└──────────────────────────────────────────────────────────────────┘
                              │
                              ▼
┌──────────────────────────────────────────────────────────────────┐
│  PHASE 4: GENERATOR IMPLEMENTATION                               │
│  ─────────────────────────────────                               │
│  • One generator per artifact type                               │
│  • Generator reads semantic model, emits artifacts               │
│  • Encode patterns and best practices in generators              │
│  • Output: Generator classes                                     │
└──────────────────────────────────────────────────────────────────┘
                              │
                              ▼
┌──────────────────────────────────────────────────────────────────┐
│  PHASE 5: INTEGRATION                                            │
│  ────────────────────                                            │
│  • Wire generators into build system                             │
│  • Define output locations for generated files                   │
│  • Configure IDE to recognize generated sources                  │
│  • Output: Working build pipeline                                │
└──────────────────────────────────────────────────────────────────┘
                              │
                              ▼
┌──────────────────────────────────────────────────────────────────┐
│  PHASE 6: ITERATION — THE STEADY STATE                           │
│  ─────────────────────────────────────                           │
│  • You steer in natural language; assistant edits the model      │
│  • Re-derive — code, tests, docs stay in lockstep                │
│  • Assistant hand-writes only infra/glue, never derived code     │
│  • DSL & generators evolve as understanding deepens              │
│  • Output: a working system; the model stays the SSOT            │
└──────────────────────────────────────────────────────────────────┘
```

### 3.1.1 Phase 0 — The intake gate (the assistant's job)

DSL-First only produces good output from an adequate understanding of the domain. **Guaranteeing that understanding is the assistant's responsibility, not the user's.** Before Phase 1, the assistant assesses the input it was given — a written spec, a ticket, a legacy repo — and decides whether it is enough to model from. It does this on its own; the user does not have to recognise a weak spec or know to ask for an interview.

**If the input is adequate**, proceed straight to Phase 1.

**If it is thin, ambiguous, or self-contradictory**, the one thing you must never do is *silently* proceed on a hidden assumption. Short of that, you have three tactics — pick by what unblocks fastest without guessing in the dark:

- **The user can answer → interview them.** Ask one question at a time, each with your recommended answer, sharpening overloaded terms into canonical names and probing edge cases with concrete scenarios. Reconcile every answer against the legacy code and surface contradictions. (This is "Brainstorm" in the README — but the assistant enters it *automatically* when the spec demands it.)
- **The user is only a messenger → hand them a question list.** When the user is relaying for a stakeholder and can't answer on the spot, don't block. Emit a structured list of the open questions — grouped, each with *why it matters* and your *provisional assumption* — for them to take away and bring back answers.
- **The answer can wait → make an educated guess and iterate.** When a gap isn't load-bearing enough to stall over, don't stall. Choose the most reasonable interpretation, **record it explicitly as a flagged assumption**, author a first-cut model on top of it, and put that assumption in front of the user *with the result*: "I assumed X — here's what it produced; correct me." A concrete iteration often surfaces the right answer faster than an abstract question.

These compose: ask about what's load-bearing, guess the rest, and list anything that has to go back to a stakeholder. So the exit condition is **not zero ambiguity — it is zero *hidden* ambiguity**: every gap is either resolved or surfaced as a flagged assumption the user can overturn (in the PRD when a full brainstorm was run, in the iteration's notes otherwise). On that condition, Phase 1 proceeds — and the first iteration *is* the question.

**Signals that should trip the gate:** undefined or overloaded terms; entities with no lifecycle; lifecycles with unreachable or dead-end states; rules stated only for the happy path; "etc."/"and so on" standing in for a real enumeration; a legacy repo that contradicts the prose. When in doubt, ask — a cheap question now is cheaper than a wrong model later.

### 3.1.2 Closing the loop — derive, run the tests, fix at the source

Deriving the artifacts is not the end of a pass — *running* them is. After generation (or interpretation), the assistant runs the generated tests, reads the results, and traces any failure to its real cause before calling the work done. The fix always goes to the **source**, never to the output:

- the failure exposes a wrong or missing rule in the model → fix the **model**, then re-derive;
- the failure is bad derivation (the generator/interpreter emits the wrong thing) → fix the **generator/interpreter**;
- the failure is in hand-written glue → fix the glue.

Editing generated code to make a test pass is the cardinal anti-pattern ([§10.2](#102-generate-and-modify)): the next re-derivation erases the edit, and meanwhile the model — the single source of truth — still lies about the system. Under **YOLO** the assistant drives this loop to green on its own; under **step-by-step** it surfaces the test results at each checkpoint for you.

### 3.1.3 Four Self-Reflect & Visual Floorplan Checkpoints (Catching LLM Shortcuts Early)

An AI coding assistant can cut corners at any phase: modeling an easy test specimen instead of the product, writing a shallow vocabulary-only `.dsl` file while pasting thousands of lines of hardcoded target-language strings into generator scripts, confusing a derived transport file (`EDN → JSON`) with the source-of-truth model, or cloning a flawed layout across multiple language lanes because parity tests pass.

The concise companion **[Checkpoints & Architecture Floorplan Guide](DSL_FIRST_CHECKPOINTS_GUIDE.md)** defines **four review stops** across Phases 0–6:
- **Stop 1 (After Phase 0/1 — Scope & Blueprint):** Separates the four strata (**S3 Methodology Language**, **S2 Product Model**, **S1 User/Specimen Model**, **S0 Transport Artifact**) and draws the initial Blueprint Floorplan before any DSL is written.
- **Stop 2 (After Phase 2/3 — Model Substance):** Verifies behavioral depth (states, transitions, procedures, and explicit `status not-built` declarations) vs. vocabulary-only fakes.
- **Stop 3 (After Phase 4/5 on Lane 1 — Derivation Honesty & Output Surface):** Prints measured technical telemetry (tools, languages, LoC by stratum, and **AST-driven LoC vs. literal template-string LoC**) plus the top-level product output tree *before* any second language lane is started.
- **Stop 4 (Phase 6 — Extension & Multi-Lane Delta):** Requires a pre-flight stratum and deliverable-surface check before executing `"extend / add language / generate"` requests.

### 3.2 The "Generate, Don't Write" Principle

**Rule**: If you're writing the same pattern more than twice, it should be derived from the model — generated, or interpreted — not hand-written.

**Examples of patterns to generate:**
- Entity classes with ID, fields, getters/setters
- State machine transition methods with validation
- Event emission on state changes
- Repository interfaces and implementations
- Configuration POJOs with validation
- JSON Schema from type definitions
- API clients from OpenAPI specs
- Test scaffolding for all transitions

### 3.3 The Separation Principle

**Rule**: Cleanly separate generated code from hand-written code.

**Strategies:**

| Strategy | Description | Pros | Cons |
|----------|-------------|------|------|
| **Separate directories** | `src/main/java` vs `src/generated/java` | Clear separation | IDE may need config |
| **Separate packages** | `com.example.domain` vs `com.example.domain.generated` | Same source root | Package clutter |
| **Partial classes** | Generated base class + manual subclass | Extend without touching generated | Inheritance hierarchy |
| **Composition** | Generated components composed in manual classes | Flexible | More wiring code |

**Recommended**: Separate directories with generated code in source control (for review and debugging).

### 3.4 What to Generate vs What to Hand-Write

A common question: *"If this is DSL-First, why isn't everything generated?"*

**Answer**: DSL-First generates **repetitive domain patterns**, not infrastructure or unique logic.

#### Generate These (Derived from the model)

| Category | Examples | Why Generate? |
|----------|----------|---------------|
| **Domain Models** | Entity classes, value objects | Consistent structure, state management |
| **State Enums** | `OrderState`, `AgentState` | Single source of truth for states |
| **Domain Events** | `OrderSubmitted`, `TaskCompleted` | Tied to state transitions in the model |
| **Transition Methods** | `submit()`, `cancel()`, `approve()` | Encode guards, events, actions from the model |
| **Schemas** | JSON Schema, OpenAPI | Derived from the model's type definitions |
| **Test Scaffolding** | Transition tests, validation tests | Generated from the model's transitions |
| **Documentation** | State diagrams, field docs | Always in sync with the model |
| **Configuration POJOs** | `CrewConfig`, `AgentConfig` | From the configuration model |

#### Hand-Write These (Infrastructure & Unique Logic)

| Category | Examples | Why Hand-Write? |
|----------|----------|-----------------|
| **Protocol Adapters** | `McpToolAdapter`, REST controllers | Translate between protocols—unique per integration |
| **External Clients** | HTTP clients, database drivers | Infrastructure, not domain |
| **Complex Business Logic** | Custom validation, algorithms | Too complex for DSL; referenced by name |
| **Build/Tooling** | Maven plugins, CLI wrappers | One-time setup |
| **Framework Integrations** | Spring config, dependency injection | Framework-specific glue code |

#### The Naming Convention

```
Generated files:
├── src/main/java/generated/         # Clearly marked directory
│   └── org/example/domain/
│       └── Order.java               # Header: "// GENERATED - DO NOT EDIT"

Hand-written files:
├── src/main/java/                   # Standard source
│   └── org/example/
│       ├── adapter/                 # Protocol adapters
│       │   └── McpToolAdapter.java  # Header: "// HAND-WRITTEN - Infrastructure"
│       └── impl/                    # Business logic implementations
│           └── OrderValidator.java
```

#### jCrew Example

| Source model | Generated | Hand-Written |
|------------|-----------|--------------|
| `jcrew.dsl` | `Agent.java`, `AgentState.java`, `AgentCreated.java` | `AgentOrchestrator.java` |
| `jcrew-mcp.dsl` | `file_read.schema.json`, `McpToolConfig.java` | `McpToolAdapter.java`, `McpToolRegistry.java` |
| `jcrew-providers.dsl` | `OpenAIGpt4oProfile.java`, `ProviderRegistry.java` | `OpenAIClient.java` |
| `jcrew-config.dsl` | `CrewConfig.java`, `crew-config.schema.json` | YAML loader, CLI |

**Key insight**: The `McpToolAdapter` is infrastructure that bridges jCrew's tool system to the MCP protocol. It's hand-written because:
1. It implements a specific protocol (JSON-RPC 2.0)
2. It's a one-time integration, not a repeating pattern
3. The model defines *what* tools exist; the adapter defines *how* to expose them

### 3.5 Two Modes of Governance: Derivation and Conformance

The methodology's central promise is **the model governs the code**. It is worth being
precise about the word *governs*, because there are **two** ways a model can govern, and
most of this guide describes only the first.

| Mode | How the model governs | Drift is caught by | Typical use |
|------|-----------------------|--------------------|-------------|
| **Derivation** | The artifact is *produced from* the model — generated (grammar-hosted) or interpreted (data-hosted). There is no independent hand-written version. | Re-derivation: the code *is* the model's output, so it cannot disagree with it. | The default for everything derivable (§3.4 "Generate These"). |
| **Conformance** | The artifact is *written by hand*, independently of the model, but a **conformance test** asserts that the hand-written thing equals what the model declares. | A test that fails the build the moment code and model disagree. | The few primitives that cannot be derived (below). |

Both keep the model as the single source of truth. The difference is only the
*enforcement mechanism*: derivation makes drift **impossible**; conformance makes it
**loud**.

#### Why conformance has to exist: the substrate cannot derive itself

Derivation is not free-standing — it runs on something. A generator runs in a build; an
interpreter runs on a runtime (a registry, a dispatcher, an evaluation loop). That
**substrate is the one component the model cannot derive**, because deriving it would
require the substrate to already exist in order to do the deriving. This is the ordinary
bootstrap problem: you cannot interpret the manifest that produces your interpreter
*using* that same interpreter; you cannot compile a compiler purely from itself. At
exactly one point the relationship has to invert.

So the foundational runtime primitive is **modelled like everything else** — it still
gets a manifest, declared in the same idiom as every other concern, so it is documented,
reviewable, and authoritative — but it is **not derived from that manifest**. Instead the
hand-written primitive is pinned to its model by a conformance test (e.g. "the operations
this manifest declares *equal* the real protocol's methods"). The manifest governs the
code; it just governs by conformance rather than by derivation.

Two consequences worth internalising:

- **"Governed, not generated" is not an escape hatch.** It does *not* mean the primitive
  has no model, and it does *not* mean the DSL was too weak to describe it (its surface —
  operations, events, invariants — usually *is* expressible). It means the primitive sits
  *under* the derivation pipeline, so its manifest is conformed-to instead of run.
- **This is a discipline, not an excuse.** Conformance is justified only for the genuine
  metacircular core (the substrate derivation depends on). Reaching for "I'll just
  hand-write it and add a conformance test" to dodge modelling a derivable concern is the
  drift anti-pattern (§10.3) wearing a disguise. If it *can* be derived, derive it.

#### What makes a conformance test trustworthy

Conformance *relocates* trust rather than removing it: with derivation you trust the
deriver; with conformance you trust the test. So a conformance test is only worth its
name if it cannot quietly stop testing anything. Two properties are load-bearing, and
both are visible by *reading the test* — they are not enforced by yet another test:

- **Independent provenance (non-vacuity).** The two sides being compared must come from
  *different* origins — e.g. one read from the model file, the other obtained by
  reflecting the live code at runtime. If both sides are derived from the model, the test
  is a tautology that can never fail. This is the single property a reviewer must always
  check, and the reason conformance terminates the "who tests the test?" regress at a
  small, readable artifact instead of an infinite tower.
- **Bidirectional check.** Assert *equality* of the two surfaces, not that one is a subset
  of the other. A subset check is blind to drift on one side (a renamed or stray element
  slips through); equality catches both directions.

#### Conformance carries a coverage obligation that derivation does not

Under derivation, a model element with *no* test still cannot drift — the code is the
model's output, so the two agree by construction; an untested element is merely untested,
not unsafe. Under conformance the code is hand-written, so a model element that *no* test
pins drifts **invisibly**: nothing produces it and nothing checks it. "Governed by
conformance" silently degrades into "governed by whichever parts someone remembered to
test."

So conformance mode needs a **second gate beyond the conformance tests themselves**: a
*coverage check* that fails the build when a model element declared as conformed (an
operation, a contract surface) has no test pinning it. The cheap, robust form is to tag
each conformance test with the model coordinate it pins, then assert — statically, so the
gate does not depend on load order — that every conformed coordinate in the model appears
in some test's tag. The coverage gate and the two properties above compose: coverage
ensures a test *exists* for each element; independent provenance and bidirectionality
ensure each such test actually *bites*.

### 3.6 Gate Discipline: Keeping Conformance Honest

§3.5 says why conformance exists and what makes one conformance test trustworthy. A
project that applies it for months collects dozens of such checks — call each one a
**gate** — and a second-order problem appears: gates that are green because they read
an empty list, counts that are printed and never limited, rules that live in a checklist
nobody runs. None of these is caught by the gates themselves.

The full treatment is its own document, the **[Gates Guide](DSL_FIRST_GATES_GUIDE.md)**.
The rules it adds, in one line each:

| # | rule | the defect it answers |
|---|------|-----------------------|
| 1 | **A rule is a program, not a paragraph.** A convention arrives with its gate in the same change. | a checklist that was never run |
| 2 | **Declare the edges, not only the nodes.** A provider declares what it returns; a wiring between two operations is a model element with a type check. | both ends were correct and the join was broken |
| 3 | **A gate is a declaration**: what it refuses, its kind, its limit, the population it must read, a planted failure. A meta-gate compares declared gates with implemented gates, in both directions. | nobody can say what the build refuses |
| 4 | **Three kinds: hard, ratchet, report.** A new rule in an old project arrives as a ratchet and is never red on arrival. A ratchet is two-sided, so its baseline only shrinks. A report has a ceiling. | a red gate that was disabled; a count that grew |
| 5 | **A gate must be able to fail.** Each gate has a planted failure that a harness puts back, and a floor on how much it reads. | a check that reads nothing |
| 6 | **Declare what is not built.** `not-built` is a status with a reason; the system answers with it, and a query lists it. | controls that do nothing over a green build |
| 7 | **Statements, not prose.** A claim that carries weight is a checkable statement or a typed field; the description only explains. | a description that was false |
| 8 | **The vocabulary is a model.** One thing, one name; the build refuses a refused synonym used as an identifier, and the glossary is derived. | two names for one thing |

Every rule is implemented in two runnable examples:
[`python-toml-gates`](../examples/python-toml-gates/README.md) and
[`java-yaml-gates`](../examples/java-yaml-gates/README.md).

---

## 4. DSL Design Patterns

### 4.1 Structural Patterns

#### 4.1.1 Hierarchical Scoping

Organize the model with nested scopes that inherit context:

```dsl
domain ecommerce {                    # Top-level scope
    description "E-commerce domain"
    
    level orders {                    # Second-level scope
        
        model Order {                 # Entity scope
            fields { ... }
            states { ... }
            transitions { ... }
        }
    }
}
```

**Benefits:**
- Natural grouping of related concepts
- Scope provides context for references
- Maps well to bounded contexts

#### 4.1.2 Reference by Name

Use named references instead of embedding definitions:

```dsl
# Good: Reference by name
model Order {
    fields {
        customer: CustomerId          # Reference to another entity
        items: list OrderItem         # Reference to value object
    }
}

# Bad: Embedded definition
model Order {
    fields {
        customer: { id: String, name: String }   # Embedded - harder to reuse
    }
}
```

#### 4.1.3 Modifier Lists

Use modifier keywords for optional properties:

```dsl
fields {
    name: string required "Customer name"
    email: string required unique "Email address"
    phone: string optional "Phone number"
    createdAt: timestamp immutable "Creation timestamp"
}
```

### 4.2 Behavioral Patterns

#### 4.2.1 State Machine Definition

Define states, transitions, guards, and actions:

```dsl
model Order {
    states {
        DRAFT, SUBMITTED, APPROVED, SHIPPED, DELIVERED, CANCELLED
    }
    
    transitions {
        DRAFT -> SUBMITTED on submit {
            guard hasItems
            emits OrderSubmitted
            actions validateInventory, calculateTotal
        }
        
        SUBMITTED -> APPROVED on approve {
            guard isValidPayment
            emits OrderApproved
            actions reserveInventory
        }
        
        * -> CANCELLED on cancel {         # From any state
            guard isCancellable
            emits OrderCancelled
            actions releaseInventory, refundPayment
        }
    }
}
```

#### 4.2.2 Validation Rules

Express business rules declaratively:

```dsl
config OrderConfig {
    fields {
        minOrderAmount: number default 10.00 "Minimum order amount"
        maxItems: integer default 100 "Maximum items per order"
    }
    
    validation {
        "minOrderAmount must be positive"
        "maxItems must be between 1 and 1000"
    }
}
```

### 4.3 Extensibility Patterns

#### 4.3.1 Annotations/Decorators

Add metadata without changing core structure:

```dsl
@aggregate
@event_sourced
model Order {
    @indexed
    fields {
        @encrypted
        customerEmail: string
        
        @audit_log
        status: OrderStatus
    }
}
```

#### 4.3.2 Extension Points

Allow custom behavior injection:

```dsl
model Order {
    transitions {
        SUBMITTED -> APPROVED on approve {
            actions {
                reserveInventory           # Built-in action
                @custom notifyWarehouse    # Custom action - implemented manually
            }
        }
    }
}
```

The generator creates a stub; developers implement the `@custom` actions.

### 4.4 Validation & Environment Patterns

#### 4.4.1 The Environment Reference

Secrets do not belong in a model — but the model still has to say *where*
a secret goes. Spell the reference, never the value:

```dsl
# Bad: the secret is in the model — on disk, in review, in every clone
steps {
    fill secret with "hunter2"
}

# Good: the model names the need; the environment supplies the value
steps {
    fill secret with env:SUT_SECRET
}
```

Rules that make this honest:

- The model **names the need** (`env:NAME`); the run reads the variable.
  The generated code carries `os.environ["SUT_SECRET"]`, not the secret.
- Needs **derive from declared use** — a `model.env_needs()` that walks
  every `env:`/`env-pool:` reference — so preflight can gate on what's
  missing *before* anything executes.
- The indirection never leaks back into artifacts: captions, journals,
  and error output name the variable (`fill secret`), never its value.
- `env-pool:` is the same pattern for single-use values (one-time
  codes): the environment is a pool consumed one-per-call, exhaustion
  is a named runtime error.

#### 4.4.2 The Named Refusal Table

A validator that throws on the first problem forces the author to fix
one error at a time. Instead, collect *refusals* — and give every
refusal a **name**:

```json
{"clause": "journey.board-to-tot.steps[2]",
 "reason": "unknown-element",
 "message": "click names no element: \"open-tot\""}
```

Rules:

- Validation **collects**, it does not throw — the author gets the
  whole list in one pass.
- The refusal's `reason` is part of the language's contract: an
  enumerable, stable name (`unknown-step`, `bad-env`, `bad-auth`…)
  that the spec lists and consumers may switch on — CLI exit codes,
  CI annotations, IDE diagnostics.
- Refusal names grow **only with the grammar** — a new language
  construct earns its refusal name in the same change.

---

## 5. Deriving Artifacts

*Deriving* turns the model into artifacts. In a **grammar-hosted** binding the deriver is a code **generator** (§5.1–§5.3.3); in a **data-hosted** binding it is an **interpreter** or a **macro** (§5.3.4). Both produce the same categories of artifact from the same model — files on disk in one case, runtime values (and optionally emitted code) in the other.

### 5.1 Artifact Types

These categories are binding-independent. The *Example* column shows grammar-hosted output (generated files); a data-hosted deriver produces the same category as a runtime value — e.g. a state-machine *function* rather than an `AgentState.java` *file*.

| Type | Input | Output | Example |
|------|-------|--------|---------|
| **Model Generator** | Entity definitions | Domain model classes | `Agent.java` |
| **State Generator** | State definitions | Enum classes | `AgentState.java` |
| **Event Generator** | Event definitions | Event record classes | `AgentActivated.java` |
| **Test Generator** | Transition definitions | Unit test classes | `AgentStateTest.java` |
| **Schema Generator** | Type definitions | JSON Schema files | `agent-schema.json` |
| **Doc Generator** | All definitions | Documentation | `domain-model.md` |
| **Diagram Generator** | State machines | PlantUML/Mermaid | `agent-states.puml` |

### 5.2 Generator Structure

```
Generator
├── Input: Semantic Model (parsed model)
├── Configuration
│   ├── Output directory
│   ├── Package/namespace
│   ├── Naming conventions
│   └── Feature flags
├── Templates/Builders
│   ├── Class structure templates
│   ├── Method body templates
│   └── Documentation templates
└── Output: Generated artifacts
```

### 5.3 Implementation Approaches

#### 5.3.1 Template-Based Generation

Use a template engine (Velocity, Freemarker, Handlebars, Jinja2):

```velocity
## Java class template
package ${package};

public class ${className} {
    #foreach($field in $fields)
    private ${field.type} ${field.name};
    #end
    
    #foreach($field in $fields)
    public ${field.type} get${field.capitalizedName}() {
        return this.${field.name};
    }
    #end
}
```

**Pros:** Familiar, visual, easy to modify  
**Cons:** String-based, no type safety, harder to test

#### 5.3.2 Builder-Based Generation

Use a code builder library (JavaPoet, Roslyn `SyntaxFactory`, KotlinPoet, ts-morph):

```java
// JavaPoet example (Java)
TypeSpec classSpec = TypeSpec.classBuilder(className)
    .addModifiers(Modifier.PUBLIC)
    .addFields(fields.stream()
        .map(f -> FieldSpec.builder(f.type(), f.name(), Modifier.PRIVATE).build())
        .toList())
    .addMethods(fields.stream()
        .map(this::generateGetter)
        .toList())
    .build();
```

```csharp
// Roslyn SyntaxFactory example (C#)
ClassDeclarationSyntax classDecl = ClassDeclaration(className)
    .AddModifiers(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.SealedKeyword))
    .AddMembers(fields
        .Select(f => ParseMemberDeclaration($"public {f.Type} {f.PascalName} {{ get; private set; }}")!)
        .ToArray());
```

**Pros:** Type-safe, refactorable, testable  
**Cons:** More verbose, steeper learning curve

#### 5.3.3 Hybrid Approach

Use builders for structure, templates for bodies:

```java
MethodSpec method = MethodSpec.methodBuilder("validate")
    .addModifiers(Modifier.PUBLIC)
    .returns(TypeName.VOID)
    .addCode(templateEngine.render("validation-body.vm", model))
    .build();
```

#### 5.3.4 Interpretation and Macros (Data-Hosted)

In a homoiconic host there is no template or builder step. You **interpret** the model — ordinary functions walk the validated data and return runtime values — or, when you want emitted code, a **macro** expands the model at compile time.

```clojure
;; Interpret: build a state machine straight from the model data
(defn transition-fn [model]
  (let [table (into {} (for [[from to _ ev] (:transitions model)] [[from ev] to]))]
    (fn [state event] (get table [state event] state))))

;; Or emit code: a macro turns the model into a typed record at compile time
(defmacro defentity [m]
  `(defrecord ~(symbol (name (:name m))) ~(mapv (comp symbol name) (keys (:fields m)))))
```

**Pros:** no parser, no template language, no build step — the model is read at runtime; macros add compile-time code only where you want it.  
**Cons:** lives inside the host language — not handed to non-programmers as a standalone tool.

Full walk-through: the [Clojure example](../examples/clojure-edn-minimal/README.md).

### 5.4 Generator / Interpreter Testing

**Test the deriver, not what it derives.** Whether the deriver is a generator, an interpreter, or a macro, the rule is the same: assert that it turns a known model into the right output.

```java
@Test
void shouldGenerateFieldWithCorrectType() {
    // Given
    FieldDef field = new FieldDef("email", "string", true);
    ModelDef model = new ModelDef("User", List.of(field));
    
    // When
    TypeSpec generated = generator.generate(model);
    
    // Then
    FieldSpec emailField = generated.fieldSpecs.get(0);
    assertEquals("email", emailField.name);
    assertEquals(ClassName.get(String.class), emailField.type);
}
```

Data-hosted, the interpreter is just a function, so the test is just a function call:

```clojure
(deftest transition-fn-derives-state-machine
  (let [step (transition-fn {:transitions [[:draft :published :on :publish]]})]
    (is (= :published (step :draft :publish)))
    (is (= :draft     (step :draft :unknown)))))   ; no transition => unchanged
```

### 5.5 Target Profiles and the Two-Tier Concept Ontology

When an emitter translates a DSL model (M2) into host code (Java, C# / .NET, Python, TypeScript, JavaScript), it is performing an ontological mapping from **platform-independent domain concepts** to **target-language constructs**. Left implicit, that mapping drifts across generators or relies on whatever legacy idiom an AI assistant happens to recall.

The **[Target Profile Specification](TARGET_DSL.md)** makes this platform binding explicit through a two-tier concept ontology (maintained as shared catalogs when paired with GAKS):

1. **Tier 1 — Abstract Programming Archetypes (`CONCEPT-prog-v1-*`):** Language-neutral constructs required by DSL-First generators — *Immutable Data Carrier* (`001`), *Closed Type Union* (`002`), *Exhaustive Pattern Branching* (`003`), *Null-Safe Optionality* (`004`), *Scoped Resource Cleanup* (`005`), *Scoped Test Fixture* (`006`), *Parallel Fan-Out* (`007`), *Immutable Collection Literal* (`008`), *Higher-Order Function* (`009`), and *External Environment Binding* (`010`).
2. **Tier 2 — Host-Language Realizations (`CONCEPT-{java,csharp,python,ts,js}-v1-*`):** Concrete language constructs linked via `realizes:` to their Tier 1 archetype and `contrasts-with:` to sibling languages:
   - **Java 21++ (`java`):** `record` (`002`), `sealed interface` (`004`), pattern-matching `switch` (`006`), JSpecify `@NullMarked` + Error Prone/NullAway (`019`), `try-with-resources` (`012`), `List.of`/`Map.of` (`011`), Virtual Threads (`009`), `var` (`003`), text blocks (`008`).
   - **C# 13 / .NET 10 (`csharp`):** `sealed record` / `readonly record struct` (`002`), closed `abstract record` hierarchies (`004`), pattern-matching `switch` expressions with `CS8509` as error (`005`), Nullable Reference Types `<Nullable>enable</Nullable>` (`019`), `using var` / `await using var` (`012`), C# 12+ collection expressions `[...]` & `FrozenDictionary<K,V>` (`011`), `Parallel.ForEachAsync` / `Task.WhenAll` (`009`), file-scoped namespaces & primary constructors (`003`), raw string literals `"""..."""` (`008`). Three profile variants cover portable apps/gates (`csharp_13_core`), cross-OS QA (`csharp_13_qa`), and in-compiler Roslyn `IIncrementalGenerator` + `net10.0-windows` (`csharp_13_win_compiler`).
   - **Python 3.12 (`python`):** `@dataclass(frozen=True, slots=True)` (`001`), `X | Y` unions (`002`), `match`/`case` + `assert_never` (`003`), `T | None` strict typing (`004`), `with` context managers (`005`), `yield` fixtures (`006`).
   - **TypeScript (`ts`):** `readonly` interfaces & `as const` (`001`), discriminated unions (`002`), exhaustive `never` narrowing (`003`), `strictNullChecks` (`004`), `using` / `Disposable` (`005`), `test.extend<T>()` (`006`).
   - **JavaScript ESM (`js`):** `Object.freeze({...})` (`001`), tagged discriminants (`002`), `?.` and `??` (`004`), `try/finally` (`005`), JSDoc `@ts-check`.

A project's `target` block selects which Tier 2 construct realizes each Tier 1 archetype (`realize ... with ...`), which idioms are preferred (`prefer ...`), and which legacy anti-patterns are refused (`avoid ...`). When generating source files, the emitter stamps `# @concept <ID>` / `// @concept <ID>` headers so every generated file is traceable to the exact concepts it embodies. See [TARGET_DSL.md](TARGET_DSL.md) for the complete grammar and mapping tables.

---

## 6. Implementation Workflow

These are the **assistant's** operations, not yours. You ask in natural language — "add a Payment entity with a refund flow" — and the assistant performs the steps below; they are written out so you can follow what happens under the hood and reach in directly when you want surgical control. ("Write integration code" and the like mean the *assistant* writes it, from your intent.)

The workflows below are shown grammar-hosted (edit a `.dsl`, regenerate, let the compiler flag callers). Data-hosted is the same loop with less ceremony: edit the `.edn`, re-validate, and re-derive live at the REPL — no regenerate step, and your tests (not a compiler) flag what the change broke.

### 6.1 Adding a New Domain Concept

**Scenario**: Add a new entity type to an existing model.

```
Step 1: Update the model file
────────────────────────
# domain.dsl
model Payment {
    fields {
        id: PaymentId
        orderId: OrderId
        amount: Money
        status: PaymentStatus
    }
    states { PENDING, AUTHORIZED, CAPTURED, REFUNDED, FAILED }
    transitions { ... }
}

Step 2: Run generator
────────────────────────
$ mvn compile  # or: npm run generate

Step 3: Implement custom actions (if any)
────────────────────────
// Manual implementation of @custom actions
public class PaymentActions {
    public void processWithStripe(Payment payment) { ... }
}

Step 4: Write integration code
────────────────────────
// Manual code that uses generated classes
public class PaymentService {
    public void processPayment(PaymentId id) {
        Payment payment = repository.findById(id);
        payment.authorize(stripeToken);  // Generated method
    }
}
```

### 6.2 Modifying Existing Concept

**Scenario**: Add a new field to an existing entity.

```
Step 1: Update the model
────────────────────────
model Order {
    fields {
        ...
        discountCode: string optional "Applied discount code"  # NEW
    }
}

Step 2: Regenerate
────────────────────────
$ mvn compile

Step 3: Compile and fix
────────────────────────
# Compiler will flag any code that needs updating
# (e.g., builder calls missing the new field)
```

### 6.3 Adding a New Generator

**Scenario**: Generate OpenAPI specs from an existing model.

```
Step 1: Create semantic model adapter (if needed)
────────────────────────
// Convert the model to OpenAPI concepts
public class OpenApiAdapter {
    public OpenApiSpec fromDomain(DomainModel domain) { ... }
}

Step 2: Implement generator
────────────────────────
public class OpenApiGenerator {
    public void generate(DomainModel model, Path outputDir) {
        OpenApiSpec spec = adapter.fromDomain(model);
        writeYaml(spec, outputDir.resolve("openapi.yaml"));
    }
}

Step 3: Wire into build
────────────────────────
// Add to orchestrator
orchestrator.addGenerator(new OpenApiGenerator(config));
```

---

## 7. Testing Strategy

### 7.1 Testing Pyramid for DSL-First

```
                    ┌─────────────┐
                   │  E2E Tests  │  Manual: Test full system
                  │             │  behavior
                 └─────────────┘
                ┌───────────────────┐
               │ Integration Tests │  Generated: Test generated
              │                   │  code compiles & runs
             └───────────────────┘
            ┌─────────────────────────┐
           │    Generator Tests      │  Manual: Test generators
          │                         │  produce correct output
         └─────────────────────────┘
        ┌───────────────────────────────┐
       │     Grammar/Parser Tests      │  Manual: Test DSL parses
      │                               │  correctly
     └───────────────────────────────┘
    ┌─────────────────────────────────────┐
   │      Semantic Model Tests           │  Manual: Test model
  │                                     │  construction
 └─────────────────────────────────────┘
```

The bottom two layers are grammar-hosted. In a data-hosted binding they collapse into **schema-validation tests** (assert the schema accepts valid models and rejects malformed ones) and **load tests** (assert `load!` assembles the expected registries) — there is no parser or parse tree to test.

### 7.2 What to Generate vs. Write

| Test Type | Generate? | Rationale |
|-----------|-----------|-----------|
| State transition tests | ✅ Yes | Derived directly from the model |
| Event emission tests | ✅ Yes | Derived from `emits` clauses |
| Validation tests | ✅ Yes | Derived from validation rules |
| Guard condition tests | ❌ No | Guards may have complex logic |
| Integration tests | ❌ No | Depend on external systems |
| Performance tests | ❌ No | Require manual tuning |

### 7.3 Generated Test Example

From the model:
```dsl
transitions {
    IDLE -> WORKING on assignTask(task: TaskId) {
        guard hasCapacity
        emits AgentAssigned
    }
}
```

Generated test:
```java
@Test
@DisplayName("Agent: IDLE -> WORKING on assignTask")
void testAssignTaskTransition() {
    // Arrange
    Agent agent = createAgentInState(AgentState.IDLE);
    TaskId taskId = new TaskId("task-123");
    
    // Act
    agent.assignTask(taskId);
    
    // Assert
    assertEquals(AgentState.WORKING, agent.getState());
    assertEventEmitted(agent, AgentAssigned.class);
}

@Test
@DisplayName("Agent: assignTask fails from WORKING state")
void testAssignTaskInvalidState() {
    // Arrange
    Agent agent = createAgentInState(AgentState.WORKING);
    
    // Act & Assert
    assertThrows(IllegalStateException.class, 
        () -> agent.assignTask(new TaskId("task-456")));
}
```

The data-hosted equivalent generates the same transition cases, but as `deftest` forms exercising the interpreter rather than a compiled class (see the `transition-fn` test in §5.4). Same coverage, derived from the same `:transitions` data.

---

## 8. Build Integration

How derivation hooks into your build depends on the binding. **Grammar-hosted** projects add a *generate-sources* step that runs the generator before compilation (§8.1–§8.4). **Data-hosted** projects often add *nothing*: the model is read and interpreted at startup, so there is no generation phase to wire in at all (§8.5).

### 8.1 Build Phase Placement (Grammar-Hosted)

```
┌─────────────────────────────────────────────────────────────────┐
│                       BUILD PIPELINE                            │
├─────────────────────────────────────────────────────────────────┤
│  1. Clean                                                       │
│  2. Generate sources (model → code)          ◄── GENERATORS RUN │
│  3. Compile generated + manual sources                         │
│  4. Run unit tests                                              │
│  5. Package                                                     │
│  6. Integration tests                                           │
└─────────────────────────────────────────────────────────────────┘
```

### 8.2 Maven Integration (Java)

```xml
<plugin>
    <groupId>org.codehaus.mojo</groupId>
    <artifactId>exec-maven-plugin</artifactId>
    <executions>
        <execution>
            <id>generate-from-dsl</id>
            <phase>generate-sources</phase>
            <goals>
                <goal>java</goal>
            </goals>
            <configuration>
                <mainClass>com.example.codegen.DslCodeGenerator</mainClass>
                <arguments>
                    <argument>${project.basedir}/src/main/dsl</argument>
                    <argument>${project.build.directory}/generated-sources/dsl</argument>
                </arguments>
            </configuration>
        </execution>
    </executions>
</plugin>

<plugin>
    <groupId>org.codehaus.mojo</groupId>
    <artifactId>build-helper-maven-plugin</artifactId>
    <executions>
        <execution>
            <id>add-generated-sources</id>
            <phase>generate-sources</phase>
            <goals>
                <goal>add-source</goal>
            </goals>
            <configuration>
                <sources>
                    <source>${project.build.directory}/generated-sources/dsl</source>
                </sources>
            </configuration>
        </execution>
    </executions>
</plugin>
```

### 8.3 .NET / MSBuild Integration (C#)

For `.NET` repositories (especially corporate Windows developer machines where Java is not installed), keep the build **100% pure .NET**:

- **Preferred (zero external script):** package the pipeline as a Roslyn incremental source generator (`IIncrementalGenerator`) with `<AdditionalFiles Include="model/domain.dsl" />` so the C# compiler derives types in-process during `dotnet build` — see [`examples/csharp-roslyn-sourcegen`](../examples/csharp-roslyn-sourcegen/README.md).
- **Standalone CLI generator:** use a native .NET parser library (**Superpower**, **Pidgin**, **Parlot**, or **Farkle**) or a pre-generated `Antlr4.Runtime.Standard` parser (avoiding Java-dependent `Antlr4BuildTasks` during everyday `dotnet build`) plus Roslyn (`Microsoft.CodeAnalysis.CSharp`):

```xml
<ItemGroup>
  <!-- Pure .NET: native parser library (e.g. Superpower / Pidgin / Farkle)
       or pre-generated ANTLR 4 C# parser + Antlr4.Runtime.Standard (zero Java at build time) -->
  <PackageReference Include="Antlr4.Runtime.Standard" Version="4.13.1" />
  <PackageReference Include="Microsoft.CodeAnalysis.CSharp" Version="5.0.0" />
</ItemGroup>

<Target Name="GenerateFromDsl" BeforeTargets="CoreCompile">
  <Exec Command="dotnet run --project ../DslGenerator/DslGenerator.csproj" />
  <ItemGroup>
    <Compile Include="$(IntermediateOutputPath)generated-sources/dsl/**/*.cs" />
  </ItemGroup>
</Target>
```

### 8.4 npm/Node.js Integration

```json
{
  "scripts": {
    "generate": "ts-node scripts/generate.ts",
    "prebuild": "npm run generate",
    "build": "tsc",
    "test": "jest"
  }
}
```

### 8.5 Data-Hosted: Often No Generation Step

In a data-hosted binding the model is data your program reads at startup, so the typical pipeline has **no build-time code generation** — there is nothing to add to the build:

```clojure
;; deps.edn — the model files are just resources on the classpath
{:paths ["src" "resources"]                ; resources/ holds the .edn models
 :deps  {metosin/malli {:mvn/version "0.16.0"}}}
```

```clojure
;; at startup: read -> validate -> derive (see the Clojure example)
(def system (load! ["notes.edn" "providers.edn"]))
```

The only case that touches the build is **macro**-based derivation (§5.3.4): macros expand at compile time, which the normal Clojure compiler already handles — still no extra plugin or generate-sources phase.

### 8.6 Incremental Generation

**Problem**: Regenerating everything on every build is slow.

**Solutions:**

1. **Checksum-based**: Hash the model files, skip if unchanged
2. **Timestamp-based**: Compare model-file mtime vs generated mtime
3. **Dependency tracking**: Track which model constructs affect which outputs

```java
public class IncrementalGenerator {
    public void generate(Path dslFile, Path outputDir) {
        String currentHash = hash(dslFile);
        String cachedHash = readCachedHash(dslFile);
        
        if (currentHash.equals(cachedHash)) {
            log.info("Model unchanged, skipping generation");
            return;
        }
        
        doGenerate(dslFile, outputDir);
        writeCachedHash(dslFile, currentHash);
    }
}
```

---

## 9. Evolution & Versioning

### 9.1 DSL Versioning Strategy

**Embed the version in the model:**
```dsl
@version "2.0"
domain ecommerce {
    ...
}
```

**Version the grammar:**
```
grammars/
├── DomainDSL_v1.g4
├── DomainDSL_v2.g4
└── DomainDSL.g4 → symlink to current
```

### 9.2 Backward Compatibility

| Change Type | Impact | Strategy |
|-------------|--------|----------|
| Add optional field | None | Safe to add |
| Add required field | Breaking | Provide default or migration |
| Rename field | Breaking | Support alias during transition |
| Remove field | Breaking | Deprecate first, remove later |
| Add new state | Minor | Generated code handles gracefully |
| Remove state | Breaking | Requires data migration |
| Change transition | Major | May affect business logic |

### 9.3 Migration Pattern

```dsl
# Version 1
model Order {
    fields {
        customerName: string required
    }
}

# Version 2 - Split name into first/last
model Order {
    fields {
        @deprecated("Use firstName and lastName")
        customerName: string optional
        
        firstName: string required
        lastName: string required
    }
    
    @migration "v1-to-v2" {
        "Split customerName into firstName and lastName"
    }
}
```

Generator produces migration code:
```java
public class OrderMigration_v1_to_v2 {
    public Order migrate(Order_v1 old) {
        String[] parts = old.getCustomerName().split(" ", 2);
        return Order.builder()
            .firstName(parts[0])
            .lastName(parts.length > 1 ? parts[1] : "")
            .build();
    }
}
```

### 9.4 How New Concepts Arrive: The Three-Channel Funnel

Host languages and libraries evolve even when the domain model does not. New target-language concepts enter a DSL-First project through three channels:

1. **Channel 1 — Human-Curated Source (Presentations, Books, Post-Mortems):** A developer or architect encounters a better construct (for example, a conference talk on modern Java 21–25 *"Java++"* covering `record`, `sealed interface`, JSpecify `@NullMarked`, and NullAway) and proposes it to improve readability or compile-time safety.
2. **Channel 2 — AI Coding Assistant Proposal:** While generating or refactoring an emitter or adapter, the assistant identifies a construct that reduces boilerplate or eliminates a bug class under the project's declared language version.
3. **Channel 3 — Toolchain / Language Upgrade:** Bumping the compiler or test runner baseline (e.g., Java 17 → 21, Python 3.10 → 3.12, TypeScript 4 → 5) unlocks constructs that were previously unavailable.

To prevent style drift (where half the codebase uses an old idiom and half uses a new one), **neither a human nor an AI assistant edits generated files or emitter templates ad hoc**. Every candidate construct follows the same three-step governance funnel:

```
  Candidate concept arrives (Talk / AI proposal / Toolchain bump)
        │
        ▼
  1. Catalog entry (CONCEPT-<lang>-v1-NNN-01-<slug>.md)
     Defines the construct, minimum version (since:), and Tier 1 archetype (realizes:)
        │
        ▼
  2. Decision gate ([!decision] state: open)
     Weighs readability, tooling compatibility, and migration impact
        │
        ▼  Human approves (state: decided)
  3. Update Target Profile (realize / prefer / avoid) + Emitter
     Regenerate all affected files atomically; gates verify 0 violations
```

If a candidate construct is rejected (for example, a non-standard compiler plugin like Manifold that breaks IDE portability), its concept page stays in the catalog with `standing: discouraged` and is added to the Target Profile's `avoid` list — preserving the institutional memory of *why* the project does not use it.

---

## 10. Anti-Patterns

### 10.1 The Kitchen Sink DSL

**Problem**: DSL tries to express everything, becomes as complex as general-purpose language.

```dsl
# Bad: Too much logic in the model
model Order {
    transitions {
        SUBMITTED -> APPROVED on approve {
            guard {
                if (items.size() > 100) {
                    return customer.tier == "PREMIUM";
                }
                return items.all(i -> inventory.check(i.productId) > i.quantity);
            }
        }
    }
}
```

**Solution**: Keep DSL declarative. Complex logic belongs in hand-written code.

```dsl
# Good: Declarative guard reference
transitions {
    SUBMITTED -> APPROVED on approve {
        guard canApproveOrder    # Implementation in code
    }
}
```

### 10.2 Generate and Modify

**Problem**: Developers modify generated files, changes lost on regeneration.

**Solution**: 
- Mark generated files clearly: `// GENERATED - DO NOT EDIT`
- Use extension points (subclassing, composition, `@custom` actions)
- Configure IDE to warn on editing generated files

### 10.3 DSL Drift

**Problem**: The model diverges from actual system behavior.

**Solution**:
- Generated code is the ONLY implementation (no parallel hand-written version)
- CI validates the model parses and generates successfully
- Runtime uses generated classes directly
- The one principled exception is the bootstrap substrate that derivation itself runs on
  (§3.5): it is hand-written, but not a *parallel* version — it is pinned to its model by
  a **conformance test** that fails the build on drift. Governance by conformance, not a
  licence to fork the implementation.

#### 10.3.1 The Silent-Skip Trap in Data-Hosted Bindings

In a **grammar-hosted** binding (Java, TypeScript), the compiler enforces the
contract between model and code: if a generated interface references a handler
that doesn't exist, compilation fails. Drift is **structurally impossible**
because the build breaks.

In a **data-hosted** binding (Clojure, EDN + interpretation), there is no
compile step. The interpreter resolves model pointers (e.g. `:handled-by
:agent.run/on-prompt`) at runtime via `requiring-resolve`. If the handler var
doesn't exist, the resolve returns `nil` and the interpreter's `when-let`
**silently skips** the registration — no error, no log, no signal. The system
boots appearing healthy, but the handler is unwired. This is the **silent-skip
trap**: drift that should be a compile error becomes a three-day debugging
session.

A validation script (`validate.clj`) that checks pointer resolution outside
the application process helps, but it has two gaps:

1. **Coverage is manual.** Each new pointer type (`:stream-fn-impl`, FSM
   guards/actions, saga step commands) requires a hand-written check in the
   validator. Missing a type means the drift goes undetected.
2. **Timing.** The validator runs before the application starts. If a handler
   is deleted between validation and boot, the validator can't catch it.

#### 10.3.2 The Thin Contract Layer Pattern

**Pattern**: Generate a single namespace from the DSL models that contains one
`delay`-wrapped `requiring-resolve` per pointer and a `check-all` function that
dereferences every delay and throws on `nil`. Load this namespace at boot time,
right after the interpreter installs all contexts.

```clojure
;; Generated from DSL manifests — do not edit by hand.
(ns contracts
  (:require [clojure.core :refer [requiring-resolve]]))

(def ^:private agent-handlers
  {:agent/on-prompt
   (delay (try (requiring-resolve 'agent.run/on-prompt) (catch Throwable _ nil)))
   :agent/on-steer
   (delay (try (requiring-resolve 'agent.run/on-steer) (catch Throwable _ nil)))})

(defn- check-map [label m]
  (doseq [[kw d] m]
    (when-not @d
      (throw (ex-info (str "DSL contract: " label " " kw " does not resolve")
                      {:pointer kw :kind label})))))

(defn check-all [registered-commands]
  (check-map "handler" agent-handlers)
  ;; ... one per context group ...
  :ok)
```

**Properties**:

- **Generated, not hand-written.** The generator reads the same DSL manifests
  as the interpreter, extracting every pointer type mechanically. New pointer
  types are covered automatically — the generator just extracts them.
- **Committed and diffed.** A stale contract file in git is a visible signal.
  The pre-commit hook regenerates and fails if the committed file differs.
- **Loaded at boot time.** `check-all` runs after the interpreter installs all
  contexts. A stale pointer is a **loud boot failure**, not a silent skip.
- **No handler bodies generated.** This is not code generation of behavior —
  it's verification of pointer integrity. The interpreter still wires handlers
  at runtime; the contract layer just confirms the pointers resolve.

**What it catches** that a validation script misses:

- `:handled-by` pointers on commands, queries, subscribers, middleware
- `:stream-fn-impl` pointers on catalogue entries (e.g. provider API families)
- State-machine guard/action symbols in `:handlers` namespaces
- Saga step commands that must be registered on the bus

**What it does NOT check** (by design):

- Payload shape conformance (a handler accepting the wrong shape is still a
  runtime malli error, not a contract-layer failure)
- Behavioral correctness (the handler exists, but does it do the right thing?)

This pattern restores the "drift is structurally impossible" guarantee from
grammar-hosted bindings to data-hosted bindings, adapted to a dynamic
language's load-time semantics instead of compile-time.

### 10.4 Over-Generation

**Problem**: Generating code that's simpler to write by hand.

```dsl
# Bad: Generating trivial utility
utility StringUtils {
    method capitalize(s: string): string
    method trim(s: string): string
}
```

**Solution**: Only generate code with patterns that benefit from consistency.

### 10.5 Tight Coupling to Generator

**Problem**: Generated code depends on generator-specific runtime library.

```java
// Bad: Requires generator's runtime
public class Order extends GeneratedEntityBase<OrderState> { ... }
```

**Solution**: Generate standalone code with no special dependencies.

### 10.6 The Gate That Cannot Fail

**Problem**: A check is green because it looks at nothing. It iterates over a list that
became empty after a refactor, or it compares two values that both come from the model,
or its scan covers one file extension of two. It prints "0 violations" on every build.

**Solution**: Give every gate a **planted failure** — put the defect back in a copy of the
project and require a red build with a named message — and a **floor** on how many things
it must read. See the [Gates Guide](DSL_FIRST_GATES_GUIDE.md) §6.

### 10.7 The Undeclared Seam

**Problem**: Both ends of a join are modelled and tested, and the join is not. A query
returns an `id` as a string; a command takes it as a UUID; a screen passes one to the
other. Every test is green, because each test exercises one end.

**Solution**: Declare what each provider returns, and declare the wiring between
operations as a model element. A gate then compares the two types.
See the [Gates Guide](DSL_FIRST_GATES_GUIDE.md) §3.

### 10.8 Prose as Substance

**Problem**: The model's weight sits in `description` strings. A gate checks that each
one exists; nothing can check that it is true. Rules live in a checklist, and promises
that are not built live in comments.

**Solution**: A claim that carries weight becomes a statement or a typed field. A rule
becomes a program. Something promised and not built becomes a declared `not-built`
status with a reason. See the [Gates Guide](DSL_FIRST_GATES_GUIDE.md) §2, §7, §8.

### 10.9 Red on Arrival

**Problem**: A new rule is switched on in an existing project and finds 400 violations.
The build is red on the first day, so the gate is disabled, or every commit skips all
the gates to get past this one.

**Solution**: Introduce the rule as a **two-sided ratchet**: freeze today's violations in
a baseline file that only shrinks, and refuse new ones. Never skip the gates wholesale.
See the [Gates Guide](DSL_FIRST_GATES_GUIDE.md) §5.

---

## 11. Case Study: jCrew

### 11.1 Project Overview

**jCrew** is a multi-agent orchestration framework using DSL-First Development.

**Model Files:**
| Model file | Purpose | Generated Artifacts | Spec |
|-----|---------|---------------------|------|
| `jcrew.dsl` | Domain models (Agent, Crew, Task, Tool) | Model classes, states, events, tests | [Kernel DSL](KERNEL_DSL.md) |
| `jcrew-behaviors.dsl` | Crew strategy behaviors (Sequential, Hierarchical, Parallel) | Executor classes, participant validators, policy objects | [Behavior DSL](BEHAVIOR_DSL.md) |
| `jcrew-providers.dsl` | LLM provider catalog, protocol bindings, selection policy | Provider profiles, HTTP config, model selector, registry | [case study](../in_depth_docs/case-study-provider-integration.md) (Kernel DSL domain) |
| `jcrew-mcp.dsl` | MCP tool definitions | Tool schemas, server configs, JSON schemas | (project-specific) |
| `jcrew-config.dsl` | Configuration schemas | Config POJOs, validators, JSON Schema | (project-specific) |

### 11.2 From model to artifacts (grammar-hosted)

The full reference implementations — ANTLR grammar (`*.g4`), semantic model
(records), extractor (parse tree → semantic model), generators (semantic model →
JavaPoet or Roslyn source), and the generated domain classes — live in
[`examples/java-antlr-minimal`](../examples/java-antlr-minimal) and
[`examples/csharp-antlr-minimal`](../examples/csharp-antlr-minimal). Rather than reproduce
~300 lines of host code here, the pipeline is five stages:

1. **Grammar** (`*.g4`) defines the concrete syntax; ANTLR produces the parser.
2. **Semantic model** — immutable records mirroring the metamodel (`DomainModel`,
   `ModelDef`, `TransitionDef`, …).
3. **Extractor** — an ANTLR visitor that walks the parse tree and builds the semantic model.
4. **Generators** — one per artifact category (model class, state enum, event record,
   transition method, test); each takes the semantic model and emits source via JavaPoet, Roslyn, or equivalent.
5. **Orchestrator** (`DslCodeGenerator.main`) runs every grammar and generator in one build step.

> This is the **grammar-hosted** binding of DSL-First. In a data/homoiconic host
> (Clojure, Lisp) stages 1–3 collapse: the DSL *is* data, validated by a schema, and the
> "generator" is interpretation or a macro — same metamodel, no parser. See §2.5 and the
> [Clojure example](../examples/clojure-edn-minimal/README.md).

### 11.3 Project Structure

```
jcrew/
├── jcrew-dsl/                          # DSL module
│   └── src/main/
│       ├── antlr4/.../dsl/
│       │   ├── KernelDSL.g4            # Core domain grammar (also parses the providers domain)
│       │   ├── BehaviorDSL.g4          # Second grammar: execution scripts
│       │   ├── McpDSL.g4               # MCP tool definitions
│       │   └── ConfigDSL.g4            # Configuration schemas
│       └── resources/
│           ├── jcrew.dsl               # Domain models                (KernelDSL.g4)
│           ├── jcrew-behaviors.dsl     # Crew strategy behaviors      (BehaviorDSL.g4)
│           ├── jcrew-providers.dsl     # Provider domain — no new .g4  (KernelDSL.g4)
│           ├── jcrew-mcp.dsl           # MCP definitions
│           └── jcrew-config.dsl        # Config schemas
│
├── jcrew-codegen/                      # Generator module
│   └── src/main/java/.../codegen/
│       ├── model/                      # Semantic models
│       │   ├── DomainModel.java         # shared by jcrew.dsl + jcrew-providers.dsl
│       │   ├── BehaviorModel.java
│       │   ├── McpModel.java
│       │   └── ConfigModel.java
│       ├── extractor/                  # DSL → Semantic model
│       │   ├── DomainModelExtractor.java
│       │   ├── BehaviorModelExtractor.java
│       │   ├── ProviderDomainExtractor.java   # reads the providers domain (DomainModel)
│       │   ├── McpModelExtractor.java
│       │   └── ConfigModelExtractor.java
│       ├── generator/                  # Semantic model → Code
│       │   ├── ModelClassGenerator.java
│       │   ├── StateEnumGenerator.java
│       │   ├── EventClassGenerator.java
│       │   ├── BehaviorExecutorGenerator.java
│       │   ├── ProviderProfileGenerator.java  # domain-specific generator, Kernel grammar
│       │   ├── McpSchemaGenerator.java
│       │   └── ConfigClassGenerator.java
│       └── DslCodeGenerator.java       # Orchestrator
│
├── jcrew-core/                         # Runtime module
│   └── src/main/java/.../
│       ├── domain/                     # GENERATED models
│       │   ├── model/
│       │   ├── event/
│       │   ├── state/
│       │   └── valueobject/
│       ├── service/                    # MANUAL services
│       ├── runtime/                    # MANUAL runtime
│       └── mcp/                        # MANUAL + GENERATED
│
└── jcrew-specs/                        # Specifications
    └── dsl/
        ├── kernel-dsl-spec.md
        └── dsl-grammar-reference.md
```

---

## 12. Quick Reference

### 12.1 DSL-First Checklist

**Before Starting:**
- [ ] Identify core domain concepts
- [ ] List repetitive patterns suitable for derivation
- [ ] Pick your binding — **grammar-hosted** (text DSL + parser) or **data-hosted** (data + schema); usually dictated by host language
- [ ] Choose tooling — parser (ANTLR/PEG) + generator (templates/builders), *or* schema (malli/spec) + interpreter/macros
- [ ] Decide where derived artifacts live

**For Each DSL:**
- [ ] Define the metamodel — a grammar (grammar-hosted) or a schema (data-hosted)
- [ ] Define the semantic model — AST classes, or just the data shape
- [ ] Implement the front end — extractor/visitor, or `read` + validate
- [ ] Implement the deriver — generators, or interpreter/macros
- [ ] Test the deriver
- [ ] Wire into the build (grammar-hosted) or load at startup (data-hosted)
- [ ] Document the model
- [ ] Declare what each provider returns, and each wiring between operations
- [ ] Declare what is promised and not built, with a reason

**Ongoing:**
- [ ] The model is the single source of truth
- [ ] Derived artifacts are never manually edited
- [ ] All changes flow through the model
- [ ] Version the DSL for breaking changes
- [ ] Every rule is a declared gate; a new rule in old code arrives as a ratchet
- [ ] Every gate has a planted failure, and the harness that runs them is green
- [ ] One thing has one name: the vocabulary is declared and the build reads it

The last three items are the [Gates Guide](DSL_FIRST_GATES_GUIDE.md) checklist in brief.

### 12.2 Technology Options & Target Profiles

See [`TARGET_DSL.md` §1.1 & §5](TARGET_DSL.md) for the complete Target Profile definitions and Rosetta Stone concept mappings:

| Language | Status & Target Profile (`TARGET_DSL.md`) | Carrier + validation | Derivation & Gates | Runnable Examples in `examples/` |
|----------|-------------------------------------------|----------------------|--------------------|----------------------------------|
| **Java 21++ (17+)** | `java_21pp` (§5.2) | text DSL · ANTLR 4 — or YAML/JSON data · SnakeYAML, Jackson | JavaPoet — or reflection + `JavacTask` AST gates + JSpecify/NullAway | [`java-antlr-minimal`](../examples/java-antlr-minimal/README.md), [`java-yaml-gates`](../examples/java-yaml-gates/README.md) |
| **C# 13 / .NET 10** | `csharp_13_core`, `csharp_13_qa`, `csharp_13_win_compiler` (§5.3) | Pure .NET (zero Java): text DSL · `Superpower`/`Pidgin`/`Farkle`, pre-generated `Antlr4.Runtime.Standard`, Roslyn `AdditionalFiles` — or YAML/JSON data · `YamlDotNet`, `System.Text.Json` | Roslyn `SyntaxFactory`, `IIncrementalGenerator` (`CA1416`) — or reflection + Roslyn `CSharpSyntaxTree.ParseText` gates | [`csharp-antlr-minimal`](../examples/csharp-antlr-minimal/README.md), [`csharp-roslyn-sourcegen`](../examples/csharp-roslyn-sourcegen/README.md), [`csharp-yaml-gates`](../examples/csharp-yaml-gates/README.md) |
| **Python 3.12+** | `python_312` (§5.1) | text DSL · Lark, ANTLR 4 — or TOML/JSON data · `tomllib`, dataclasses | `ast` / template emitter — or `importlib` + `ast.walk` gates + `mypy --strict` | [`python-toml-gates`](../examples/python-toml-gates/README.md), [`tools/check_all_grammars.py`](../tools/check_all_grammars.py) |
| **Clojure / Lisp** | *(Data-hosted EDN)* | **EDN data · malli, clojure.spec (no parser)** | **interpretation, or macros** | [`clojure-edn-minimal`](../examples/clojure-edn-minimal/README.md), [`clojure-edn-contexts`](../examples/clojure-edn-contexts/README.md) |
| **Rust 1.96+** | `rust_196` (§5.6) | text DSL · pest, nom — or YAML/JSON data · `serde`, `schemars` | Rust emitter, `quote` / proc-macros + `cargo test` + `clippy -D warnings` | Specified in [`TARGET_DSL.md` §5.6](TARGET_DSL.md) |
| **TypeScript 5.6+** | `ts_pwtest` (§5.4) | text DSL · PEG.js, Chevrotain — or typed literals · Zod | Emitter / `ts-morph` + `tsc --strict` + `@playwright/test` | Specified in [`TARGET_DSL.md` §5.4](TARGET_DSL.md) |
| **JavaScript ESM** | `js_esm_pwtest` (§5.5) | text DSL or JSON/YAML data | Emitter → frozen ESM objects + JSDoc `@ts-check` + `@playwright/test` | Specified in [`TARGET_DSL.md` §5.5](TARGET_DSL.md) |
| **Go** | *Planned / Contributor Target* | text DSL · ANTLR 4, Participle — or YAML/JSON | `jennifer`, `text/template` | Open for contribution |
| **Kotlin** | *Planned / Contributor Target* | text DSL · ANTLR 4 — or YAML/JSON | `KotlinPoet` | Open for contribution |
| **Any other language (*Bring Your Own*)** | `target <custom_id>` ([`TARGET_DSL.md` §5.7](TARGET_DSL.md)) | text DSL parsed by **Python (`Lark`) / Java / C#** — or native YAML/TOML/JSON reader | Cross-language emitter (Python/Java/C# emitting target code) or native data-hosted interpreter + Python gates | See [`TARGET_DSL.md` §5.7](TARGET_DSL.md) |

### 12.3 Common Patterns Summary

| Pattern | Use When | Example |
|---------|----------|---------|
| State Machine | Entity has lifecycle states | Order, Agent, Task |
| Configuration Schema | Need validated config POJOs | CrewConfig, AgentConfig |
| API Schema | Generate from/to API specs | OpenAPI, GraphQL |
| Event Sourcing | Need event definitions | DomainEvent types |
| Repository | Need data access layer | AgentRepository |
| Validation Rules | Business rules in the model | "amount must be positive" |

### 12.4 Glossary

| Term | Definition | Binding |
|------|------------|---------|
| **AST** | Abstract Syntax Tree — structured representation of parsed text | grammar-hosted |
| **Extractor** | Component that builds the semantic model from a parse tree | grammar-hosted |
| **Grammar** | Formal specification of a text DSL's syntax (e.g. `.g4`) | grammar-hosted |
| **Parse Tree** | Concrete syntax tree produced by a parser | grammar-hosted |
| **EDN** | Extensible Data Notation — Clojure's data literal; the carrier of a data-hosted DSL | data-hosted |
| **Schema** | Data-shape spec that validates a data-hosted model (malli, clojure.spec) — the data-hosted analogue of a grammar | data-hosted |
| **Interpreter** | A function that derives behaviour by walking the model data at runtime | data-hosted |
| **Macro** | A compile-time function that expands model data into code — data-hosted code generation | data-hosted |
| **Deriver / Generator** | Component that turns a model into artifacts (a generator, interpreter, or macro) | both |
| **Metamodel (M2)** | The concepts a model is built from — expressed as a grammar or a schema | both |
| **Semantic Model** | In-memory representation of the DSL's domain concepts | both |
| **Meta-program** | A program that operates on other programs | both |
| **Single Source of Truth** | One authoritative definition from which all artifacts are derived | both |
| **Gate** | A program that reads the model, the code, or both, and stops the build when a rule is broken | both |
| **Ratchet** | A gate over a rule the project does not meet yet: a baseline file freezes today's violations, new ones fail, and the baseline only shrinks | both |
| **Planted failure** | A named defect put back into a copy of the project to prove that a gate fires | both |
| **Wiring** | A declared edge of the model: a value one operation returns and another receives | both |
| **Target Profile** | Declarative platform binding (`TARGET_DSL.md`) specifying host language version, runner, driver, tooling, complexity budget, and Tier 1 → Tier 2 concept mappings | both |
| **Concept Ontology** | Hierarchy of abstract programming/QA archetypes (`Tier 1`) and concrete host-language/tool realizations (`Tier 2`) stamped as `@concept` tags by emitters | both |

---

## Appendix A: Further Reading

**Books:**
- *Domain-Specific Languages* - Martin Fowler
- *Language Implementation Patterns* - Terence Parr
- *Domain-Driven Design* - Eric Evans

**Tools:**
- [ANTLR 4](https://www.antlr.org/) - Parser generator
- [JavaPoet](https://github.com/square/javapoet) - Java code generation
- [Roslyn (.NET Compiler Platform)](https://github.com/dotnet/roslyn) - C# syntax tree construction and source generation
- [ts-morph](https://ts-morph.com/) - TypeScript AST manipulation

**Specifications:**
- [JSON Schema](https://json-schema.org/) - Schema definition standard
- [OpenAPI](https://www.openapis.org/) - API specification standard

---

## Appendix B: Template Starter

Pick the layout for your binding.

**Grammar-hosted** (text DSL → parser → generated code):

```
my-project/
├── dsl/
│   ├── grammar/
│   │   └── MyDSL.g4
│   └── definitions/
│       └── domain.dsl
├── codegen/
│   ├── model/
│   │   └── SemanticModel.java
│   ├── extractor/
│   │   └── DslExtractor.java
│   ├── generator/
│   │   └── CodeGenerator.java
│   └── Main.java
├── core/
│   ├── generated/           # Generated code goes here
│   └── runtime/             # Manual runtime code
└── build.gradle / pom.xml / *.csproj
```

**Data-hosted** (EDN model → schema → interpret at startup — no codegen tree):

```
my-project/
├── resources/
│   └── definitions/
│       └── domain.edn       # the model — just data
├── src/
│   └── myproject/
│       ├── dsl/
│       │   ├── schema.clj    # malli/spec schema (the "grammar")
│       │   └── load.clj      # read → validate → assemble registries
│       └── runtime.clj       # functions that interpret the model
└── deps.edn
```

---

**Document Version**: 1.0  
**Last Updated**: 2026-06-11  
**License**: Apache 2.0 — https://github.com/everapp-org/dsl-first/blob/main/LICENSE
