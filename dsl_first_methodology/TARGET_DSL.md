# Target Profile Specification (v0.1 — Platform Binding & Concept Mapping)

> **Origin**: Part of the [DSL-First Methodology](https://github.com/everapp-org/dsl-first) open-source project.
> **License**: Apache 2.0 — see [LICENSE](../LICENSE)

**Version:** 0.1  
**Companions:** [Kernel DSL v1.3](KERNEL_DSL.md) · [Behavior DSL v1.0](BEHAVIOR_DSL.md) · [Verification DSL v1.0](VERIFICATION_DSL.md) · [Catalog DSL v0.1](CATALOG_DSL.md) · [Gates Guide](DSL_FIRST_GATES_GUIDE.md)  
**Purpose:** The Kernel, Behavior, Verification, and Catalog DSLs define a **Platform-Independent Model (PIM)** — what the domain manages, what procedures it runs, what claims must hold, and what declaration tables exist. When a generator or emitter translates that PIM into executable host code (Rust, Java, C# / .NET, Python, TypeScript, JavaScript, Clojure), it requires a **Target Profile (Platform Binding)**: an explicit declaration of the target language version, runner, driver, compile-time tooling, complexity budgets, and the mapping from abstract programming/QA archetypes to concrete target-language constructs.

---

## TL;DR — this file can be used alone

**What it gives you.** A declarative **Target Profile** (`target <name> { ... }`) that governs *how* an emitter translates a DSL model into one or more host languages, which language constructs it prefers or refuses, and which `@concept` provenance tags it stamps into generated files.

**Prerequisites: none.** Every term this file uses is defined below.

**Use it now.** Give this file to your AI coding assistant with one of these prompts.

| you want to | say to the assistant |
|---|---|
| define a target lane for code generation | *"Read TARGET_DSL.md. Write a `target` profile for our project (language version, test runner, driver, compile-time checks, preferred constructs, and refused anti-patterns). Show me the profile before generating code."* |
| emit multiple language lanes from one model | *"Read TARGET_DSL.md. Using our single DSL model, generate deterministic implementations for the declared `target` profiles (`rust-196`, `python-312`, `java-21pp`, `csharp-13-qa`, `ts-pwtest`, `js-esm-pwtest`) and stamp `@concept` tags for every realized construct."* |
| upgrade a target language baseline (e.g. Java 11 → Java 21++) | *"Read TARGET_DSL.md §4 and §6. Update our Java target profile to Java 21++ (`record`, `sealed interface`, pattern-matching `switch`, JSpecify `@NullMarked` + NullAway), regenerate the code, and run the build gates."* |
| propose a new language construct | *"Read TARGET_DSL.md §7. Open a `[!decision]` proposal comparing the candidate construct against our current Target Profile before changing the emitter."* |

**The whole specification in one example.**

```dsl
target java_21pp {
    description "Modern Java 21 LTS ('Java++') + JUnit 5 + Playwright + JSpecify/NullAway"
    language    java "21"
    runner      junit "5.11"
    driver      playwright "1.49"

    catalogs    prog, java, istqb, qa, playwright, junit

    tooling {
        nullability   jspecify "1.0.0" package_default NullMarked
        static_check  error_prone "2.36.0", nullaway "0.12.3"
        compiler_args "-Werror", "-XDcompilePolicy=simple"
    }

    constructs {
        // Archetype -> Target realization
        realize CONCEPT-prog-v1-001-01-immutable-data-carrier       with CONCEPT-java-v1-002-01-records
        realize CONCEPT-prog-v1-002-01-closed-type-union            with CONCEPT-java-v1-004-01-sealed-classes
        realize CONCEPT-prog-v1-003-01-exhaustive-branching         with CONCEPT-java-v1-006-01-pattern-matching-instanceof-and-switch
        realize CONCEPT-prog-v1-004-01-null-safe-optionality        with CONCEPT-java-v1-019-01-jspecify-and-nullaway
        realize CONCEPT-prog-v1-005-01-scoped-resource-cleanup      with CONCEPT-java-v1-012-01-try-with-resources-and-cleaner
        realize CONCEPT-prog-v1-006-01-scoped-test-fixture          with CONCEPT-junit-v1-001-01-per-method-test-instance-lifecycle
        realize CONCEPT-prog-v1-008-01-immutable-collection-literal with CONCEPT-java-v1-011-01-immutable-collection-factories
        realize CONCEPT-prog-v1-010-01-external-environment-binding with CONCEPT-java-v1-031-01-system-getenv-binding

        prefer  CONCEPT-java-v1-003-01-local-variable-type-inference
        prefer  CONCEPT-java-v1-008-01-text-blocks
        prefer  CONCEPT-java-v1-009-01-virtual-threads

        avoid   CONCEPT-java-v1-030-01-double-brace-initialization-antipattern
        avoid   CONCEPT-java-v1-028-01-manifold-compiler-plugin-tradeoffs
    }

    budget {
        max_method_lines        40
        max_nesting_depth       3
        max_parameters          5
    }
}
```

---

## 1. Why a Target Profile Exists

Without an explicit Target Profile, an AI coding assistant or code generator makes silent, ad-hoc platform choices inside emitter templates:
- It emits Java 8 mutable POJOs with getters/setters when the project runs on Java 21 (`record` + `sealed interface`).
- It emits raw `null` returns without nullability annotations or mixes `Optional<T>` into class fields.
- It emits `Thread.sleep(...)` or brittle XPath locators in one language lane while using semantic role locators and auto-waiting in another.

Separating the **Domain Model (PIM)** from the **Target Profile (Platform Binding)** gives three guarantees:
1. **One domain model, many target lanes.** The domain files (`kernel.dsl`, `behaviors.dsl`, `verification.dsl`, `catalog.dsl`) stay 100% free of host-language syntax. Switching from Java 11 to Java 21++, or adding Rust, C# / .NET, Python, TypeScript, and JavaScript lanes, touches only the Target Profile and the emitter bound to it.
2. **Ontological traceability (`@concept`).** Every construct the emitter writes is chosen by mapping an abstract **Tier 1 Archetype** (`CONCEPT-prog-v1-*` or `CONCEPT-qa-v1-*`) to the Target Profile's **Tier 2 Realization** (`CONCEPT-rust-v1-*`, `CONCEPT-java-v1-*`, `CONCEPT-csharp-v1-*`, `CONCEPT-python-v1-*`, `CONCEPT-ts-v1-*`, `CONCEPT-js-v1-*`, `CONCEPT-playwright-v1-*`, `CONCEPT-selenium-v1-*`). When paired with GAKS, the emitter stamps `# @concept <ID>` or `// @concept <ID>` into the generated code so a checker (`gaks_check.py --code`) verifies every link and learners can read the concept pages side by side.
3. **Governed evolution.** New language features (e.g., from a conference presentation like *"Java++"*, or a new Rust, .NET/C#, JDK, Python, or TypeScript release) do not sneak into half the codebase by accident; they enter through a reviewable Target Profile update.

### 1.1 Supported Target Languages & Profiles at a Glance

The table below lists all target languages covered in this repository, their canonical Target Profile identifiers, and how to target **any unlisted language**:

| Target Language | Status in Repo | Profile ID(s) (§5) | Tier 2 Concept Prefix (§4) | Primary Derivation & Gate Toolchain | Runnable Example(s) in `examples/` |
|---|---|---|---|---|---|
| **Python 3.12+** | Profile + Runnable Example | `python_312` (§5.1) | `CONCEPT-python-v1-*`, `CONCEPT-pytest-v1-*` | `tomllib` + `importlib` interpreter, or Python AST emitter + `pytest` + `mypy --strict` | [`python-toml-gates`](../examples/python-toml-gates/README.md) |
| **Java 21++ (17+)** | Profile + Runnable Examples | `java_21pp` (§5.2) | `CONCEPT-java-v1-*`, `CONCEPT-junit-v1-*` | `ANTLR 4` + `JavaPoet`, or `SnakeYAML` + reflection + `JavacTask` AST gates + JSpecify/NullAway | [`java-antlr-minimal`](../examples/java-antlr-minimal/README.md), [`java-yaml-gates`](../examples/java-yaml-gates/README.md) |
| **C# 13 / .NET 10** | 3 Profiles + 3 Runnable Examples | `csharp_13_core`, `csharp_13_qa`, `csharp_13_win_compiler` (§5.3) | `CONCEPT-csharp-v1-*`, `CONCEPT-nunit-v1-*`, `CONCEPT-xunit-v1-*` | Pure .NET (zero Java): `Superpower`/`Pidgin`/`Farkle` + Roslyn `SyntaxFactory`, in-compiler `IIncrementalGenerator` (`CA1416`), or `YamlDotNet` + reflection + Roslyn AST gates | [`csharp-superpower-minimal`](../examples/csharp-superpower-minimal/README.md), [`csharp-roslyn-sourcegen`](../examples/csharp-roslyn-sourcegen/README.md), [`csharp-yaml-gates`](../examples/csharp-yaml-gates/README.md) |
| **TypeScript 5.6+** | Profile + Rosetta Stone | `ts_pwtest` (§5.4) | `CONCEPT-ts-v1-*`, `CONCEPT-pwtest-v1-*` | Emitter → strict TS (`readonly`, discriminated unions, `never`) + `@playwright/test` | §5.4 |
| **JavaScript ESM** | Profile + Rosetta Stone | `js_esm_pwtest` (§5.5) | `CONCEPT-js-v1-*`, `CONCEPT-pwtest-v1-*` | Emitter → Node 22+ ESM (`Object.freeze`) + JSDoc `@ts-check` + `@playwright/test` | §5.5 |
| **Rust 1.96+** | Profile + Rosetta Stone | `rust_196` (§5.6) | `CONCEPT-rust-v1-*` | Rust emitter / proc-macros + `serde`/`schemars` + `cargo test` + `clippy -D warnings` | §5.6 |
| **Clojure** | Runnable Examples | *(Data-hosted EDN)* | — | `EDN` + `malli` schema + runtime interpreters / compile-time macros | [`clojure-edn-minimal`](../examples/clojure-edn-minimal/README.md), [`clojure-edn-contexts`](../examples/clojure-edn-contexts/README.md) |
| **Go / Kotlin** | *Planned / Contributor Target* | — | — | Go (`ANTLR 4`/`Participle` + `jennifer`) · Kotlin (`ANTLR 4` + `KotlinPoet`) | [Methodology Guide §12.2](DSL_FIRST_METHODOLOGY_GUIDE.md#122-technology-options) |
| **Any other language (*Bring Your Own Target*)** | **Custom Target Profile (§5.7)** | `target <custom_id> { ... }` (§5.7) | `CONCEPT-<lang>-v1-*` | Cross-language **Python (`Lark`) / Java / C# emitter**, native **data-hosted reader**, or native **AST builder** | §5.7 |

---

## 2. Metamodel (M2): Core Concepts

### 2.1 `target`
A named platform binding configuration. A project with a single implementation language declares one `target`; a multi-lane reference project (such as `tafbase`) declares one `target` per lane (`rust_196`, `python_312`, `java_21pp`, `csharp_13_core`, `csharp_13_qa`, `csharp_13_win_compiler`, `ts_pwtest`, `js_esm_pwtest`).

### 2.2 `language`, `runner`, and `driver`
- `language <id> "<version>"` — the host compiler or runtime baseline (`rust "1.96"`, `java "21"`, `csharp "13"`, `python "3.12"`, `typescript "5.6"`, `javascript "ES2024"`).
- `runner <id> "<version>"` — the test or execution harness (`cargo_test "1.96"`, `junit "5.11"`, `nunit "4.2"`, `xunit "2.9"`, `pytest "8.3"`, `pwtest "1.49"`).
- `driver <id> "<version>"` — the automation or protocol engine (`axum "0.8"`, `playwright "1.49"`, `selenium "4.27"`, `http "std"`).

### 2.3 `catalogs`
The list of shared GAKS concept catalogs imported by this target lane (e.g., `prog, rust, qa`, `prog, java, istqb, qa, playwright, junit`, or `prog, csharp, istqb, qa, playwright, nunit`). In a GAKS-enabled repository, these map directly to the `"catalogs"` array in `gaks.project.json`.

### 2.4 `tooling`
Compile-time and static-analysis gates enforced on all generated and hand-written code in this lane (e.g., `clippy "-D warnings"` / `rustfmt "--check"` for Rust; JSpecify `@NullMarked` + Error Prone + NullAway for Java; `<Nullable>enable</Nullable>` + `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` + Roslyn `NetAnalyzers` for C# / .NET; `mypy --strict` / `ruff` for Python; `tsc --noEmit --strict` for TypeScript; `tsc --allowJs --checkJs` for JavaScript ESM).

### 2.5 `constructs` (`realize`, `prefer`, `avoid`)
- `realize <Archetype-ID> with <Realization-ID>` — binds a language-neutral Tier 1 archetype (`CONCEPT-prog-v1-*` or `CONCEPT-qa-v1-*`) to the exact Tier 2 language/tool concept (`CONCEPT-<lang>-v1-*`) the emitter must produce.
- `prefer <Concept-ID>` — enables idiopathic target constructs that do not require a 1-to-1 cross-language archetype (e.g., `CONCEPT-java-v1-003-01-local-variable-type-inference`, `CONCEPT-java-v1-008-01-text-blocks`).
- `avoid <Concept-ID>` — explicitly forbids legacy or hazardous constructs (`standing: discouraged`), such as `CONCEPT-java-v1-030-01-double-brace-initialization-antipattern` or `CONCEPT-java-v1-028-01-manifold-compiler-plugin-tradeoffs`.

### 2.6 `budget`
Quantitative readability and complexity bounds enforced on generated and hand-written code in the lane (`max_method_lines`, `max_nesting_depth`, `max_parameters`).

---

## 3. Formal Grammar (EBNF)

```ebnf
start            = target_block+

target_block     = "target" NAME "{" target_body "}"
target_body      = (description | language_decl | runner_decl | driver_decl
                   | catalogs_decl | tooling_block | constructs_block | budget_block)+

description      = "description" STRING
language_decl    = "language" NAME STRING
runner_decl      = "runner" NAME STRING
driver_decl      = "driver" NAME STRING
catalogs_decl    = "catalogs" NAME ("," NAME)*

tooling_block    = "tooling" "{" tooling_entry+ "}"
tooling_entry    = NAME value (","? value)*

constructs_block = "constructs" "{" construct_rule+ "}"
construct_rule   = "realize" CONCEPT_ID "with" CONCEPT_ID
                 | "prefer" CONCEPT_ID
                 | "avoid" CONCEPT_ID

budget_block     = "budget" "{" budget_entry+ "}"
budget_entry     = NAME INTEGER

value            = STRING | INTEGER | BOOLEAN | NAME
CONCEPT_ID       = /CONCEPT-[a-z0-9]+-v[0-9]+-[0-9]{3}-[0-9]{2}-[a-z0-9-]+/
NAME             = /[A-Za-z_][A-Za-z0-9_.-]*/
STRING           = ESCAPED_STRING
INTEGER          = /[0-9]+/
BOOLEAN          = "true" | "false"

%import common.ESCAPED_STRING
%import common.WS
%ignore WS
COMMENT          : "//" /[^\n]*/
%ignore COMMENT
```

*Data-hosted note:* Just like the Kernel and Gates specifications, a Target Profile may be written in the text grammar above (`targets.dsl`), or as structured data in JSON/YAML/TOML/EDN (`targets.json` / `targets.toml` / `targets.edn`) with identical keys.

---

## 4. The Cross-Language Concept Mapping Matrix (Rosetta Stone)

When an emitter translates a DSL model across multiple target lanes, every M2 construct maps first to a **Tier 1 Archetype** and then, via the active `target` profile, to the **Tier 2 Realization**:

### 4.1 Programming Archetypes (`CONCEPT-prog-v1-*`)

| DSL Construct (M2) | Tier 1 Archetype (`prog`) | Rust (`rust`) | Java 21++ (`java`) | C# 13 / .NET 10 (`csharp`) | Python 3.12 (`python`) | TypeScript (`ts`) | JavaScript ESM (`js`) |
|---|---|---|---|---|---|---|---|
| `model` / `entry` value carrier | `CONCEPT-prog-v1-001-01-immutable-data-carrier` | `CONCEPT-rust-v1-001-01-derive-structs` (`#[derive(Debug, Clone, PartialEq)] struct`) | `CONCEPT-java-v1-002-01-records` (`record`) | `CONCEPT-csharp-v1-002-01-records` (`sealed record` / `readonly record struct`) | `CONCEPT-python-v1-001-01-frozen-dataclass` (`@dataclass(frozen=True, slots=True)`) | `CONCEPT-ts-v1-001-01-readonly-interface-and-type` (`readonly` interface / `as const`) | `CONCEPT-js-v1-001-01-object-freeze-and-destructuring` (`Object.freeze({...})`) |
| `states` / outcome variants | `CONCEPT-prog-v1-002-01-closed-type-union` | `CONCEPT-rust-v1-002-01-tagged-enums` (`enum State { ... }`) | `CONCEPT-java-v1-004-01-sealed-classes` (`sealed interface ... permits`) | `CONCEPT-csharp-v1-004-01-closed-record-hierarchies` (`abstract record` with `private` ctor + `sealed record` cases) | `CONCEPT-python-v1-002-01-union-type` (`X \| Y` union) | `CONCEPT-ts-v1-002-01-discriminated-union` (`type U = A \| B`) | `CONCEPT-js-v1-002-01-tagged-object-discriminant` (`{ kind: '...' }`) |
| `transitions` / `bind` dispatch | `CONCEPT-prog-v1-003-01-exhaustive-branching` | `CONCEPT-rust-v1-003-01-exhaustive-match` (`match (state, trigger) { ... }`) | `CONCEPT-java-v1-006-01-pattern-matching-instanceof-and-switch` + `005-01-switch-expressions` | `CONCEPT-csharp-v1-005-01-pattern-matching-switch-expressions` (`switch` expression + `CS8509` as error) | `CONCEPT-python-v1-003-01-structural-pattern-matching` (`match`/`case` + `assert_never`) | `CONCEPT-ts-v1-003-01-exhaustive-switch-never` (`switch` + `never`) | `CONCEPT-js-v1-003-01-switch-with-default-throw` (`switch` + default `throw`) |
| `optional` field / nullable return | `CONCEPT-prog-v1-004-01-null-safe-optionality` | `CONCEPT-rust-v1-004-01-option-and-result` (`Option<T>`, `Result<T, E>`) | `CONCEPT-java-v1-019-01-jspecify-and-nullaway` (`@NullMarked`, `@Nullable`) + `013-01-optional-discipline` | `CONCEPT-csharp-v1-019-01-nullable-reference-types` (`<Nullable>enable</Nullable>`, `T?`, `[NotNullWhen]`) | `CONCEPT-python-v1-004-01-none-aware-typing` (`T \| None`, strict mypy) | `CONCEPT-ts-v1-004-01-strict-null-checks` (`strictNullChecks`) | `CONCEPT-js-v1-004-01-nullish-coalescing-and-optional-chaining` (`?.`, `??`) |
| Scoped session / client handle | `CONCEPT-prog-v1-005-01-scoped-resource-cleanup` | `CONCEPT-rust-v1-005-01-raii-drop-guards` (RAII `Drop` guards) | `CONCEPT-java-v1-012-01-try-with-resources-and-cleaner` (`try (...)`) | `CONCEPT-csharp-v1-012-01-using-declarations-and-async-disposable` (`using var` / `await using var`) | `CONCEPT-python-v1-005-01-context-manager` (`with ...:`) | `CONCEPT-ts-v1-005-01-using-disposable` (`using` / `try-finally`) | `CONCEPT-js-v1-005-01-try-finally-and-explicit-resource-management` |
| Scoped test fixture | `CONCEPT-prog-v1-006-01-scoped-test-fixture` | `CONCEPT-rust-v1-006-01-tempfile-isolated-world` (`tempfile::TempDir` isolated world) | `CONCEPT-java-v1-001-01-junit-lifecycle-annotations` (`@BeforeEach`/`@AfterEach`) | `CONCEPT-csharp-v1-001-01-test-fixture-lifecycle` (NUnit `[SetUp]`/`[TearDown]` or xUnit `IAsyncLifetime`) | `CONCEPT-python-v1-006-01-pytest-yield-fixture` (`@pytest.fixture` + `yield`) | `CONCEPT-ts-v1-006-01-typed-test-fixture-extension` (`test.extend<T>()`) | `CONCEPT-js-v1-006-01-async-fixture-callback` (`async ({ page }, use) =>`) |
| `parallelForEach` / fan-out | `CONCEPT-prog-v1-007-01-parallel-fan-out` | `CONCEPT-rust-v1-012-01-tokio-joinset-and-rayon` (`tokio::task::JoinSet` / `rayon`) | `CONCEPT-java-v1-009-01-virtual-threads` (`newVirtualThreadPerTaskExecutor`) | `CONCEPT-csharp-v1-009-01-parallel-foreach-async-and-tasks` (`Parallel.ForEachAsync` / `Task.WhenAll`) | `CONCEPT-python-v1-007-01-taskgroup-and-executor` (`TaskGroup` / `Executor`) | `CONCEPT-ts-v1-007-01-typed-promise-concurrency` (`Promise.all`) | `CONCEPT-js-v1-007-01-promise-all-and-allsettled` (`Promise.all`) |
| Static catalog tables / lists | `CONCEPT-prog-v1-008-01-immutable-collection-literal` | `CONCEPT-rust-v1-007-01-const-slices-and-vecs` (`const &[T]` / `LazyLock`) | `CONCEPT-java-v1-011-01-immutable-collection-factories` (`List.of`, `Map.of`, `Stream.toList()`) | `CONCEPT-csharp-v1-011-01-collection-expressions-and-frozen-collections` (`[...]` to `IReadOnlyList<T>` / `FrozenDictionary<K,V>`) | `CONCEPT-python-v1-008-01-tuple-and-frozenset` (`tuple`, `frozenset`, `MappingProxyType`) | `CONCEPT-ts-v1-008-01-readonly-array-and-const-tuple` (`ReadonlyArray<T>`, `as const`) | `CONCEPT-js-v1-008-01-frozen-array-and-map-set` (`Object.freeze([...])`) |
| Guard / predicate / transform | `CONCEPT-prog-v1-009-01-higher-order-function` | `CONCEPT-rust-v1-013-01-fn-traits-and-closures` (`impl Fn(&T) -> bool`) | `CONCEPT-java-v1-014-01-lambdas-and-method-references` (`Predicate<T>`, `::`) | `CONCEPT-csharp-v1-014-01-lambdas-and-method-groups` (`Func<T, bool>` / `Predicate<T>` / method group) | `CONCEPT-python-v1-009-01-callable-and-protocol` (`Callable`, `Protocol`) | `CONCEPT-ts-v1-009-01-generic-function-signature` (`(x: T) => boolean`) | `CONCEPT-js-v1-009-01-arrow-functions-and-closures` (`(x) => ...`) |
| `env:NAME` / `env-pool:NAME` | `CONCEPT-prog-v1-010-01-external-environment-binding` | `CONCEPT-rust-v1-008-01-std-env-typed-config` (`std::env::var` typed config) | `CONCEPT-java-v1-031-01-system-getenv-binding` (`System.getenv`) | `CONCEPT-csharp-v1-031-01-environment-variable-binding` (`Environment.GetEnvironmentVariable`) | `CONCEPT-python-v1-010-01-os-environ-get` (`os.environ.get`) | `CONCEPT-ts-v1-010-01-typed-env-config` (`process.env`) | `CONCEPT-js-v1-010-01-process-env-binding` (`process.env.KEY ?? ...`) |

### 4.2 QA & Test Automation Archetypes (`CONCEPT-istqb-v1-*` → `CONCEPT-qa-v1-*` → Tool/Runner)

| ISTQB Foundation (`istqb`) | QA Archetype (`qa`) | Playwright (`playwright`) | Selenium 4 (`selenium`) | Runner Realization (`junit` / `nunit` / `xunit` / `pytest` / `pwtest`) |
|---|---|---|---|---|
| `012-01-test-oracle`, `014-01-entry-and-exit-criteria` | `001-01-arrange-act-assert` | Setup → Action → `expect(locator)` | Setup → Action → `wait.until` + `assertEquals` | JUnit `@Test` / NUnit `[Test]` / xUnit `[Fact]` / pytest `def test_*` / PW `test(...)` |
| `005-01-test-types` | `002-01-the-locator-ladder` | `002-01-semantic-locators` (`getByRole`, `getByLabel`, `getByTestId`) | `002-01-by-locators-and-webelement` (`By.id`, `By.cssSelector`, `RelativeLocator`) | — |
| `006-01-static-vs-dynamic-testing` | `003-01-synchronization-and-actionability` | `003-01-auto-waiting-and-actionability` | `003-01-webdriverwait-and-expected-conditions` | — |
| `013-01-confirmation-vs-regression-testing` | `004-01-session-and-context-isolation` | `001-01-browser-context-page-hierarchy` + `008-01-storage-state-reuse` | `001-01-webdriver-session-lifecycle` + `010-01-remote-webdriver-and-grid` | `junit-001` / `nunit-001` / `xunit-001` / `pytest-001` / `pwtest-001` |
| `004-01-test-levels`, `014-01-entry-and-exit-criteria` | `006-01-api-fixture-seeding` | `005-01-api-request-context` | `005-01-external-http-seeding` | Fixture precondition |
| `012-01-test-oracle` | `007-01-hard-vs-soft-assertions` | `004-01-web-first-assertions` | `004-01-one-shot-dom-assertions` | `junit-003-assertall` / `nunit-003-assert-multiple` / `pytest-003-assert` / `pwtest-003-expect-soft` |
| `001-01-error-defect-failure`, `015-01-defect-lifecycle` | `008-01-failure-funnel-and-artifacts` | `006-01-trace-viewer-and-artifacts` | `006-01-takes-screenshot-and-logs` | `junit-004-testwatcher` / `nunit-004-testcontext` / `pytest-004-makereport` / `pwtest-004-automatic-trace` |
| `007-01-equivalence-partitioning`, `008-01-boundary-value-analysis` | Data-driven parameterization | — | — | `junit-002-parameterized-test` / `nunit-002-testcasesource` / `xunit-002-theory` / `pytest-002-mark-parametrize` / `pwtest-002-data-driven-test-loop` |

---

## 5. Reference Target Profiles for Multi-Lane Projects

Below are the standard Target Profiles used in multi-lane QA and application codebases:

### 5.1 Lane 1: Python 3.12 + pytest + Playwright (`python_312`)
- **Language & Tooling:** Python 3.12+, `pytest` 8.x, `playwright` Python sync API, `ruff` / `mypy --strict`.
- **Key Realizations:** `@dataclass(frozen=True, slots=True)` for all catalog and state records; `match`/`case` for transition dispatch; `@pytest.fixture` with `yield` for `BrowserContext` / `Page` lifecycle; `os.environ.get` for `env:` bindings.

### 5.2 Lane 2: Modern Java 21++ + JUnit 5 + Playwright (`java_21pp`)
- **Language & Tooling:** Java 21 LTS (forward-compatible with Java 25), JUnit Jupiter 5.11+, Playwright Java 1.49+, **JSpecify 1.0.0** (`@NullMarked` at package level, `@Nullable` on optional components), **Google Error Prone** + **Uber NullAway** configured in Maven `maven-compiler-plugin`.
- **Key Realizations:** `record` with compact constructors for immutable data carriers; `sealed interface ... permits ...` + exhaustive switch expressions with record patterns; `List.of` / `Map.of` / `Stream.toList()` for unmodifiable collections; `var` for local variables with clear right-hand types; multi-line text blocks `"""..."""`; `try-with-resources` on `Playwright` / `Browser` / `BrowserContext`.
- **Refused Anti-Patterns:** Double-brace initialization (`CONCEPT-java-v1-030-01-double-brace-initialization-antipattern`), non-standard javac AST plugins like Manifold (`CONCEPT-java-v1-028-01-manifold-compiler-plugin-tradeoffs`), Lombok `@Data`/`@Value` where standard `record` applies (`CONCEPT-java-v1-027-01-selective-lombok-with-modern-java`).

### 5.3 Lane 3: Modern C# 13 / .NET 10 (`csharp_13_core`, `csharp_13_qa`, `csharp_13_win_compiler`)

The C# / .NET target lane targets **Windows** as the primary OS while preserving cross-platform execution on **Linux and macOS**, with **zero Java or Python dependency** required to build, run, or test on corporate Windows developer machines. For grammar-hosted parsing in pure .NET, use native C# libraries (**Superpower**, **Pidgin**, **Parlot**, **Farkle**) or an in-compiler **Roslyn `IIncrementalGenerator`** (never Java-dependent `Antlr4BuildTasks`). Three clean variants cover distinct levels of build coupling and OS surface:

#### Variant A — `csharp_13_core` (Portable Cross-OS Core & Data-Hosted Gates)
- **Target OS & Runtime:** Windows, Linux, and macOS via portable `net10.0` (or `net8.0` LTS baseline), C# 13+.
- **Language & Tooling:** `<Nullable>enable</Nullable>`, `<ImplicitUsings>enable</ImplicitUsings>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, `<AnalysisLevel>latest-all</AnalysisLevel>`, **xUnit** (`2.9+` / `v3`) or **NUnit 4**, **YamlDotNet** / `System.Text.Json` source generators, and **Roslyn** (`Microsoft.CodeAnalysis.CSharp`) for AST code emission and source-inspection gates (`CSharpSyntaxTree.ParseText`, without compiling).
- **Runnable Example:** [`examples/csharp-yaml-gates`](../examples/csharp-yaml-gates/README.md) (data-hosted YAML model + 10 declared gates + 15 planted failures) and [`examples/csharp-superpower-minimal`](../examples/csharp-superpower-minimal/README.md) (pure-.NET grammar-hosted Superpower parser + Roslyn `SyntaxFactory`, zero Java).

#### Variant B — `csharp_13_qa` (Cross-OS Test Automation & Drop-In QA Lane)
- **Target OS & Runtime:** Windows primary (Edge/Chrome/Desktop resolution matrices), full Linux & macOS CI execution (`net10.0`).
- **Language & Tooling:** Variant A + **Microsoft.Playwright** (`1.49+`) and/or **Selenium.WebDriver** (`4.27+`), **NUnit 4** (`[Test]`, `[TestCaseSource]`, `[Category]`, `Assert.Multiple`) or **xUnit**, plus **Reqnroll** when Gherkin `.feature` step binding is required.
- **Key Realizations:** `sealed record` and `readonly record struct` for catalog entries and state payloads; `abstract record` with `private` constructor + `sealed record` cases for closed type unions; exhaustive `switch` expressions with `CS8509` promoted to error; C# 12+ collection expressions `[...]` backed by `IReadOnlyList<T>` and `FrozenDictionary<K,V>`; `using var` / `await using var` for deterministic driver/context cleanup.

```dsl
target csharp_13_qa {
    description "Modern C# 13 on .NET 10 (Windows-first, Linux/macOS portable) + NUnit 4 + Playwright + Roslyn"
    language    csharp "13"
    runner      nunit "4.2"
    driver      playwright "1.49"

    catalogs    prog, csharp, istqb, qa, playwright, nunit

    tooling {
        nullability   nullable_reference_types "enable"
        static_check  roslyn_analyzers "latest-all"
        compiler_args "-warnaserror", "-nullable:enable"
    }

    constructs {
        realize CONCEPT-prog-v1-001-01-immutable-data-carrier       with CONCEPT-csharp-v1-002-01-records
        realize CONCEPT-prog-v1-002-01-closed-type-union            with CONCEPT-csharp-v1-004-01-closed-record-hierarchies
        realize CONCEPT-prog-v1-003-01-exhaustive-branching         with CONCEPT-csharp-v1-005-01-pattern-matching-switch-expressions
        realize CONCEPT-prog-v1-004-01-null-safe-optionality        with CONCEPT-csharp-v1-019-01-nullable-reference-types
        realize CONCEPT-prog-v1-005-01-scoped-resource-cleanup      with CONCEPT-csharp-v1-012-01-using-declarations-and-async-disposable
        realize CONCEPT-prog-v1-006-01-scoped-test-fixture          with CONCEPT-csharp-v1-001-01-test-fixture-lifecycle
        realize CONCEPT-prog-v1-007-01-parallel-fan-out             with CONCEPT-csharp-v1-009-01-parallel-foreach-async-and-tasks
        realize CONCEPT-prog-v1-008-01-immutable-collection-literal with CONCEPT-csharp-v1-011-01-collection-expressions-and-frozen-collections
        realize CONCEPT-prog-v1-009-01-higher-order-function        with CONCEPT-csharp-v1-014-01-lambdas-and-method-groups
        realize CONCEPT-prog-v1-010-01-external-environment-binding with CONCEPT-csharp-v1-031-01-environment-variable-binding

        prefer  CONCEPT-csharp-v1-003-01-file-scoped-namespaces-and-primary-constructors
        prefer  CONCEPT-csharp-v1-008-01-raw-string-literals

        avoid   CONCEPT-csharp-v1-030-01-mutable-poco-without-required-or-init
        avoid   CONCEPT-csharp-v1-028-01-blocking-task-result-or-wait-antipattern
    }

    budget {
        max_method_lines        40
        max_nesting_depth       3
        max_parameters          5
    }
}
```

#### Variant C — `csharp_13_win_compiler` (Compile-Time Roslyn Source Generator + Windows-Native Extensions)
- **Target OS & Runtime:** Portable `<TargetFramework>net10.0</TargetFramework>` by default (runs on Windows, Linux, and macOS with `[SupportedOSPlatform("windows")]` + `OperatingSystem.IsWindows()` guards); optionally multi-target `<TargetFrameworks>net10.0;net10.0-windows</TargetFrameworks>` when adding WPF/WinUI/Win32 desktop slices.
- **Derivation:** In-compiler **Roslyn Incremental Source Generator (`IIncrementalGenerator`)** consuming `<AdditionalFiles Include="model/**/*.dsl" />` during `dotnet build` so IDE IntelliSense sees generated C# types immediately without an external codegen script.
- **Windows-Native Surface:** Uses `[SupportedOSPlatform("windows")]` (enforced by `CA1416` platform compatibility analyzer) around Windows-specific automation/desktop APIs (Windows UIAutomation / FlaUI, Win32 `[LibraryImport]`, Registry, or WPF/WinUI hosts).
- **Production Toolchain & Runnable Example:** [`dotnet/KernelDsl`](../dotnet/KernelDsl/README.md) (full pure-.NET Kernel DSL v1.3 parser, §6 validator, wildcard expander, `IIncrementalGenerator` with exact `.dsl` IDE diagnostics, xUnit/NUnit test emitter, and Markdown/Mermaid docs emitter) and [`examples/csharp-roslyn-sourcegen`](../examples/csharp-roslyn-sourcegen/README.md) (minimal `IIncrementalGenerator` + `[SupportedOSPlatform("windows")]` host extension).

### 5.4 Lane 4: TypeScript + `@playwright/test` (`ts_pwtest`)
- **Language & Tooling:** TypeScript 5.6+, `@playwright/test` 1.49+, `tsconfig.json` with `"strict": true`, `"noUncheckedIndexedAccess": true`, `"exactOptionalPropertyTypes": true`.
- **Key Realizations:** `readonly` interfaces and `as const` objects/tuples (`CONCEPT-ts-v1-001-01-readonly-interface-and-type`, `008-01-readonly-array-and-const-tuple`); discriminated unions with exhaustive `never` checks (`CONCEPT-ts-v1-002-01-discriminated-union`, `003-01-exhaustive-switch-never`); strongly-typed `test.extend<Fixtures>()` (`CONCEPT-ts-v1-006-01-typed-test-fixture-extension`, `CONCEPT-pwtest-v1-001-01-test-extend-fixtures`); web-first `await expect(locator)...` assertions.

### 5.5 Lane 5: JavaScript ESM + `@playwright/test` (`js_esm_pwtest`)
- **Language & Tooling:** Node 22+ ES Modules (`"type": "module"`), `@playwright/test` 1.49+, JSDoc `@ts-check` for zero-build static verification.
- **Key Realizations:** `Object.freeze({...})` and frozen arrays (`CONCEPT-js-v1-001-01-object-freeze-and-destructuring`, `008-01-frozen-array-and-map-set`); optional chaining `?.` and nullish coalescing `??` (`CONCEPT-js-v1-004-01-nullish-coalescing-and-optional-chaining`); `test.extend({...})` async fixture callbacks (`CONCEPT-js-v1-006-01-async-fixture-callback`).

### 5.6 Lane 6: Rust + Tokio + Axum + Cargo Test (`rust_196`)
- **Language & Tooling:** Rust 1.96+ (edition 2024), `cargo test`, `clippy -D warnings`, `rustfmt --check`, `--all-targets --all-features`.
- **Key Realizations:** `#[derive(Debug, Clone, PartialEq)]` structs (`CONCEPT-rust-v1-001-01-derive-structs`); closed tagged `enum` lifecycles (`CONCEPT-rust-v1-002-01-tagged-enums`) paired with exhaustive `match` dispatch (`CONCEPT-rust-v1-003-01-exhaustive-match`); `Option<T>` / `Result<T, E>` (`CONCEPT-rust-v1-004-01-option-and-result`); RAII `Drop` guards (`CONCEPT-rust-v1-005-01-raii-drop-guards`); `tempfile`-isolated test worlds (`CONCEPT-rust-v1-006-01-tempfile-isolated-world`); `thiserror` domain errors (`CONCEPT-rust-v1-009-01-thiserror-domain-errors`) and `serde` / `schemars` contract serialization (`CONCEPT-rust-v1-010-01-serde-and-schemars-contracts`).
- **Refused Anti-Patterns:** `.unwrap()` in library code (`CONCEPT-rust-v1-030-01-unwrap-in-library-code`), unnecessary `unsafe` blocks (`CONCEPT-rust-v1-031-01-unnecessary-unsafe-blocks`), and blocking I/O on an async runtime (`CONCEPT-rust-v1-032-01-blocking-io-on-async-runtime`).

```dsl
// Reference Target Profile: Rust 1.96 + Tokio + Axum + Serde/Schemars + Cargo Test
target rust_196 {
    description "Idiomatic Rust 1.96 + Tokio + Axum 0.8 + Serde/Schemars + Cargo Test"
    language    rust "1.96"
    runner      cargo_test "1.96"
    driver      axum "0.8"

    catalogs    prog, rust, qa

    tooling {
        linter        clippy "-D warnings"
        formatter     rustfmt "--check"
        compiler_args "--all-targets", "--all-features"
    }

    constructs {
        realize CONCEPT-prog-v1-001-01-immutable-data-carrier       with CONCEPT-rust-v1-001-01-derive-structs
        realize CONCEPT-prog-v1-002-01-closed-type-union            with CONCEPT-rust-v1-002-01-tagged-enums
        realize CONCEPT-prog-v1-003-01-exhaustive-branching         with CONCEPT-rust-v1-003-01-exhaustive-match
        realize CONCEPT-prog-v1-004-01-null-safe-optionality        with CONCEPT-rust-v1-004-01-option-and-result
        realize CONCEPT-prog-v1-005-01-scoped-resource-cleanup      with CONCEPT-rust-v1-005-01-raii-drop-guards
        realize CONCEPT-prog-v1-006-01-scoped-test-fixture          with CONCEPT-rust-v1-006-01-tempfile-isolated-world
        realize CONCEPT-prog-v1-008-01-immutable-collection-literal with CONCEPT-rust-v1-007-01-const-slices-and-vecs
        realize CONCEPT-prog-v1-010-01-external-environment-binding with CONCEPT-rust-v1-008-01-std-env-typed-config

        prefer  CONCEPT-rust-v1-009-01-thiserror-domain-errors
        prefer  CONCEPT-rust-v1-010-01-serde-and-schemars-contracts
        prefer  CONCEPT-rust-v1-011-01-workspace-crate-boundaries

        avoid   CONCEPT-rust-v1-030-01-unwrap-in-library-code
        avoid   CONCEPT-rust-v1-031-01-unnecessary-unsafe-blocks
        avoid   CONCEPT-rust-v1-032-01-blocking-io-on-async-runtime
    }

    budget {
        max_method_lines        50
        max_nesting_depth       3
        max_parameters          5
    }
}
```

### 5.7 Bring Your Own Target Language (`custom` — Python/Cross-Language Emitter or Native Data-Hosted)

DSL-First is **never restricted to the languages pre-cataloged in §5.1–§5.6**. Because the Kernel, Behavior, Verification, and Catalog DSLs contain zero host-language syntax, any programming language (C++, Swift, Dart, PHP, Ruby, Elixir, Scala, Zig, Kotlin, Go, etc.) can be added by declaring a `target <id> { ... }` block and choosing one of **three implementation paths** (in order of least effort):

1. **Path A — Cross-Language Emitter (Python `Lark` / Java / C# generator → Target Source):**
   - **Zero parser work in the target language.** Reuse Python + `lark` (just like [`tools/check_all_grammars.py`](../tools/check_all_grammars.py) parses the exact EBNF blocks from the `.md` specifications) or an existing C#/Java generator to parse your `.dsl` models into a semantic model and emit source files, tests, and docs in your target language.
2. **Path B — Data-Hosted Model + Cross-Language Gates:**
   - Carry the model in YAML, TOML, or JSON (like [`java-yaml-gates`](../examples/java-yaml-gates/README.md) and [`csharp-yaml-gates`](../examples/csharp-yaml-gates/README.md)). Read it at startup with your target language's standard YAML/TOML/JSON library, wire handlers by name/table, and run the 10 gates + planted-failure harness in a 200-line Python script ([Gates Guide §13](DSL_FIRST_GATES_GUIDE.md#13-bindings-python-java-c-and-others): *"The gates can be in a different language from the application"*).
3. **Path C — Native Grammar-Hosted Toolchain:**
   - Generate a native lexer/parser using ANTLR 4 (which supports C++, Go, Swift, PHP, Dart, Java, C#, Python, TypeScript) or a native parser combinator, and emit code using your target language's AST/code-builder library (e.g., `jennifer` for Go, `KotlinPoet` for Kotlin, Clang AST / templates for C++).

When onboarding a new language, map the 10 Tier 1 Programming Archetypes (`CONCEPT-prog-v1-001..010` in §4.1) to your target language's idiomatic constructs inside `constructs { realize ... with ... }`.

---

## 6. Emitting `@concept` Provenance Annotations

When a project uses DSL-First together with **GAKS** (Governance & Architecture Knowledge System), every generated file stamps the GAKS `@concept` annotations of the Tier 0/1/2 concepts its emitter used:

```java
// GENERATED FROM DSL — DO NOT EDIT
// @concept CONCEPT-prog-v1-001-01-immutable-data-carrier
// @concept CONCEPT-java-v1-002-01-records
// @concept CONCEPT-java-v1-011-01-immutable-collection-factories
// @concept CONCEPT-java-v1-019-01-jspecify-and-nullaway
```

The GAKS code checker (`gaks_check.py --code` or `check.mjs --code`) scans the generated source tree and verifies that every `@concept` annotation resolves to an accepted `CONCEPT` document in the project's corpus or imported catalogs (`code-link-unresolved: 0`). Simultaneously, the GAKS static site (`site.mjs`) builds a clickable backlink from each concept page to the exact files and lines in the codebase that realize it.

---

## 7. Governance: How New Concepts Arrive (The 3-Channel Funnel)

Programming languages and test tools evolve continuously. New concepts arrive from three sources:
1. **Channel 1 — Human-Curated Source (Talks, Books, Post-Mortems):** An architect or developer watches a talk (e.g., *"Java++"*) or reads a post-mortem and wants to adopt a construct for better readability or safety.
2. **Channel 2 — AI Assistant Proposal:** During code generation or refactoring, the AI coding assistant notices that a newer construct (e.g., Java 24 `Gatherers.windowFixed` or Playwright `page.clock`) would simplify a generated helper.
3. **Channel 3 — Upstream Toolchain Release:** A project upgrades its compiler or test runner (e.g., Java 21 → 25, Playwright 1.40 → 1.50).

**Rule:** Neither the AI assistant nor a developer may silently change the emitter to output a new language construct ad hoc. Every candidate construct passes through a three-step funnel:
1. **Catalog the Concept (`CONCEPT-<cat>-v1-NNN-01-<slug>.md`):** Record what the construct is (`## Definition`), why it exists (`## Why it exists`), its minimum version (`since:`), and which archetype it realizes (`realizes:`).
2. **Open a Decision Gate (`[!decision]` with `state: open`):** Compare the candidate against the current Target Profile (`constructs_prefer`, `constructs_avoid`, `budget`, compiler requirements).
3. **Promote on Approval (`state: decided`):** Once approved by the human maintainer, update the `target` block (`realize` / `prefer` / `avoid`), update the deterministic emitter, and regenerate the codebase in one atomic commit.

