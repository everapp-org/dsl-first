# DSL-First in C# / .NET: a YAML model, and gates that can fail

A runnable data-hosted pipeline in modern C# 13 / .NET 10 (`csharp_13_core`), with **YamlDotNet** to read the model and **Roslyn** (`Microsoft.CodeAnalysis.CSharp`) to parse C# source files without compiling them. The model is YAML. An interpreter wires a small task application from the model via `System.Reflection`. Ten **gates** hold the model and the hand-written code together, and a harness proves that each gate can fail.

This is the C# / .NET twin of [`java-yaml-gates`](../java-yaml-gates/README.md) and [`python-toml-gates`](../python-toml-gates/README.md), and the companion of the [Gates Guide](../../dsl_first_methodology/DSL_FIRST_GATES_GUIDE.md). The application, the model, and the ten gates are the same. Only the host mechanisms differ.

The `status`, `reason`, `result` and `wirings` keys of the model are the data-hosted form of the [Kernel DSL v1.2](../../dsl_first_methodology/KERNEL_DSL.md) elements for status and wiring (§3.7, §3.8, and the table in §4.1).

## Run it

You need the .NET 10 SDK (portable across Windows, Linux, and macOS).

```bash
cd examples/csharp-yaml-gates

dotnet test                                              # compile, then 8 xUnit tests: the application, the gates, the planted failures
dotnet run --project src/TaskApp -- gates                # the gates: exit 0 when every rule holds
dotnet run --project src/TaskApp -- verify-gates         # put 15 defects back; each gate must fire
dotnet run --project src/TaskApp -- generate-docs        # derive docs/generated/ from the model
```

Expected from the gates:

```
ok    described                  ratchet  read 9   1 in the baseline
ok    docs-fresh                 hard     read 3
ok    event-declared             hard     read 3
ok    gates-declared             hard     read 10
ok    handler-resolves           hard     read 6
ok    not-built-count            report   read 7   count 1, ceiling 1
ok    not-built-stated           hard     read 7
ok    single-registration-site   hard     read 10
ok    vocabulary                 hard     read 25
ok    wiring-typed               hard     read 1

10 gates, 0 failure(s)
```

`dotnet test` is the one command for a pre-commit hook and for CI: the tests run the gates and the planted failures.

## How this relates to the other examples

| | `csharp-superpower-minimal` | `python-toml-gates` | `java-yaml-gates` | this example |
|---|---|---|---|---|
| Binding | grammar-hosted | data-hosted | data-hosted | data-hosted |
| Host language | C# / .NET | Python | Java | C# / .NET |
| Model carrier | a text file with its own grammar | TOML | YAML | YAML |
| Model → code | C# source is generated via Roslyn | `importlib` + `getattr` | `Class.forName` + `getMethod` | `Assembly.GetType` + `GetMethod` |
| Checks on the model | the grammar | ten declared gates | the same ten gates | the same ten gates |
| Planted failures | — | 14 | 15 | 15 |

C# / .NET can host both bindings. Use the grammar-hosted one ([`csharp-superpower-minimal`](../csharp-superpower-minimal/README.md)) when you want generated types that the C# compiler checks. Use this one when the model must stay plain data that a second tool, or a second language, can read.

## What is in it

```
model/                         THE MODEL — the single source of truth
  contexts/tasks.yaml            commands, queries, events, a subscriber
  contexts/audit.yaml            a middleware and a query
  app.yaml                       the composition, and the WIRINGS between operations
  language.yaml                  the vocabulary: one thing, one name
  gates.yaml                     every gate, declared, with its planted failures
  baselines/described.txt        the frozen debt of one ratchet. It only shrinks
src/TaskApp/
  Model.cs                       read the model
  Bus.cs                         the one seam; refuses what the model does not declare
  Interpreter.cs                 wires the application. The ONE legal registration site
  Tasks/ Audit/                  hand-written bodies
  Tools/Gates.cs                 the gates
  Tools/VerifyGates.cs           the planted-failure harness
  Tools/GenerateDocs.cs          the deriver for docs/generated/
  Program.cs                     CLI entry point (gates | verify-gates | generate-docs)
docs/generated/                DERIVED — never edited by hand
tests/TaskApp.Tests/AppTest.cs the application, the conformance test, and both tools
```

## How each technique is done in C# / .NET

| technique | in this example |
|---|---|
| read the model | YamlDotNet (`YamlStream`), into `IReadOnlyDictionary<string, object?>` and `IReadOnlyList<object?>` |
| a pointer resolves | `handled_by: Everapp.TaskApp.Tasks.Handlers#Create` → `Assembly.GetType` + `GetMethod` (`BindingFlags.Public \| BindingFlags.Static`) with the parameter types of the level |
| one registration site | Roslyn's `CSharpSyntaxTree.ParseText` reads each `.cs` source file and walks `InvocationExpressionSyntax`. No compile step, no MSBuild workspace needed |
| wiring types agree | a plain comparison of the two declared types |
| derived files are fresh | derive again in memory, compare with the committed file |
| planted failures | copy the project to a temporary directory, edit one file, run the gates on the copy in the same .NET process |
| runs on every change | `dotnet test` |

## The points that are specific to C# / .NET

### 1. The pointer gate checks the method signature, not only the name

In Python, `handler-resolves` asks if the pointer is a callable. In C# (as in Java), reflection gives more. The gate asks for a `public static` method with the exact parameter types of its level: `(IDictionary<string, object?>, IDictionary<string, object?>, Bus.Emit)` for a command or a query, `(IDictionary<string, object?>, string, IDictionary<string, object?>)` for a subscriber or a middleware.

So this example has the same 15th planted failure as the Java one. It points a query at a real method that has the shape of a middleware:

```
FAIL [handler-resolves] tasks.list: handled_by 'Everapp.TaskApp.Audit.Middleware#Record'
     is not a public static method that takes (State, Payload, Emit).
     Write the method, or correct the pointer.
```

### 2. The gate that reads C# source uses Roslyn `CSharpSyntaxTree.ParseText` without compiling

`single-registration-site` must find a call to `RegisterHandler`, `RegisterSubscriber`, or `RegisterMiddleware` in any `.cs` file that is not `Interpreter.cs`. A text search would also find the name in a comment or in a string. This gate uses `CSharpSyntaxTree.ParseText` from `Microsoft.CodeAnalysis.CSharp` and walks `InvocationExpressionSyntax` nodes:

```
FAIL [single-registration-site] src/TaskApp/Tasks/Queries.cs:8
     calls RegisterHandler. Declare the operation in model/contexts/ and let the interpreter wire it.
```

It only parses syntax trees in memory. So it needs no compilation and inspects a planted `.cs` source file in milliseconds.
