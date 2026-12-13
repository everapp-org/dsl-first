using System.Collections.Immutable;
using System.Text;
using Everapp.KernelDsl;
using Everapp.KernelDsl.SourceGenerator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Everapp.KernelDsl.Tests;

/// <summary>
/// Verifies Roslyn <see cref="KernelDslIncrementalGenerator"/> incremental caching &amp; IDE diagnostics,
/// generated xUnit/NUnit test suites, Markdown/Mermaid living docs, and <c>KernelDsl.Cli</c>.
/// </summary>
public sealed class SourceGeneratorAndEmittersTests
{
    private sealed class InMemoryAdditionalText : AdditionalText
    {
        private readonly SourceText _text;

        public InMemoryAdditionalText(string path, string content)
        {
            Path = path;
            _text = SourceText.From(content, Encoding.UTF8);
        }

        public override string Path { get; }

        public override SourceText GetText(CancellationToken cancellationToken = default) => _text;
    }

    private static CSharpCompilationOptions StrictCompilationOptions() =>
        new(
            OutputKind.DynamicallyLinkedLibrary,
            generalDiagnosticOption: ReportDiagnostic.Error,
            specificDiagnosticOptions: new Dictionary<string, ReportDiagnostic>
            {
                ["CS1701"] = ReportDiagnostic.Suppress,
                ["CS1702"] = ReportDiagnostic.Suppress
            });

    private static MetadataReference[] GetCoreMetadataReferences()
    {
        string tpa = (string)(AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")
            ?? throw new InvalidOperationException("TRUSTED_PLATFORM_ASSEMBLIES is unavailable."));
        return tpa
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToArray();
    }

    [Fact]
    public void IncrementalGeneratorCachesUnchangedDslFilesAcrossUnrelatedCSharpEdits()
    {
        string invoicePath = Path.Combine(GrammarParityTests.FindRepoRoot(), "examples", "kernel-dsl-v1.3", "invoice.dsl");
        var additional = new AdditionalText[] { new InMemoryAdditionalText(invoicePath, File.ReadAllText(invoicePath)) };

        var compilation1 = CSharpCompilation.Create(
            "CacheTest",
            new[] { CSharpSyntaxTree.ParseText("public class A { }") },
            GetCoreMetadataReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: new[] { new KernelDslIncrementalGenerator().AsSourceGenerator() },
            additionalTexts: additional,
            driverOptions: new GeneratorDriverOptions(default, trackIncrementalGeneratorSteps: true));

        driver = driver.RunGenerators(compilation1);
        GeneratorDriverRunResult run1 = driver.GetRunResult();
        Assert.Empty(run1.Diagnostics);
        Assert.Equal(3, run1.GeneratedTrees.Length);

        // Add an unrelated C# syntax tree and re-run — the KernelDslCompile step MUST be Cached!
        var compilation2 = compilation1.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public class B { }"));
        driver = driver.RunGenerators(compilation2);
        GeneratorDriverRunResult run2 = driver.GetRunResult();
        Assert.Empty(run2.Diagnostics);

        var trackedSteps = run2.Results[0].TrackedSteps[KernelDslIncrementalGenerator.CompileStepTrackingName];
        Assert.NotEmpty(trackedSteps);
        Assert.All(trackedSteps.SelectMany(s => s.Outputs), output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason));
    }

    [Fact]
    public void IncrementalGeneratorReportsExactFileLineColumnDiagnosticsForInvalidDsl()
    {
        const string badDsl = """
            domain Broken {
                level domain {
                    model Order {
                        states { Draft, Closed }
                        initial Draft
                        final Closed
                        transitions {
                            Draft -> Closed on close
                            Closed -> Draft on reopen
                        }
                    }
                }
            }
            """;

        var additional = new AdditionalText[] { new InMemoryAdditionalText("models/order.dsl", badDsl) };
        var compilation = CSharpCompilation.Create(
            "DiagTest",
            Array.Empty<SyntaxTree>(),
            GetCoreMetadataReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: new[] { new KernelDslIncrementalGenerator().AsSourceGenerator() },
            additionalTexts: additional);

        driver = driver.RunGenerators(compilation);
        GeneratorDriverRunResult result = driver.GetRunResult();

        Diagnostic diag = Assert.Single(result.Diagnostics);
        Assert.Equal(DiagnosticIds.TransitionFromFinalState, diag.Id);
        FileLinePositionSpan lineSpan = diag.Location.GetLineSpan();
        Assert.Equal("models/order.dsl", lineSpan.Path);
        Assert.Equal(9, lineSpan.StartLinePosition.Line + 1);
    }

    [Fact]
    public void GeneratedXUnitTestSuiteCompilesCleanlyInMemoryWithRoslyn()
    {
        string invoicePath = Path.Combine(GrammarParityTests.FindRepoRoot(), "examples", "kernel-dsl-v1.3", "invoice.dsl");
        CompilationResult compiled = KernelDslParser.Compile(File.ReadAllText(invoicePath), invoicePath);
        Assert.True(compiled.Success);

        var codeArtifacts = CSharpCodeEmitter.Emit(compiled.Document!);
        var xunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.XUnit);
        var nunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.NUnit);

        Assert.Single(xunitArtifacts);
        Assert.Single(nunitArtifacts);
        Assert.Contains("[global::NUnit.Framework.TestFixture]", nunitArtifacts[0].Content, StringComparison.Ordinal);
        Assert.Contains("[global::NUnit.Framework.Test]", nunitArtifacts[0].Content, StringComparison.Ordinal);

        var trees = codeArtifacts.Concat(xunitArtifacts)
            .Select(a => CSharpSyntaxTree.ParseText(a.Content, path: a.FileName))
            .ToArray();

        var compilation = CSharpCompilation.Create(
            "GeneratedXUnitCompileCheck",
            trees,
            GetCoreMetadataReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    }

    [Fact]
    public void ServiceCatalogNotBuiltOperationsAndWiringsEmitCompilableCodeAndDocs()
    {
        const string modelText = """
            domain Tasks {
                description "Task management."
                level application {
                    service TaskService {
                        operation listTasks returns many (task_id: Int, title: String)
                        operation completeTask(task_id: Int) returns (task_id: Int, done: Bool) status in-progress
                        operation archiveTask(task_id: Int) status not-built reason "Retention policy undecided."
                    }
                }
                wiring completeFromList {
                    description "List row feeds completeTask."
                    from TaskService.listTasks.task_id
                    to   TaskService.completeTask.task_id
                }
            }
            """;

        CompilationResult compiled = KernelDslParser.Compile(modelText, "tasks.dsl");
        Assert.True(compiled.Success);

        var codeArtifacts = CSharpCodeEmitter.Emit(compiled.Document!);
        var xunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.XUnit);
        var docsArtifacts = LivingDocsEmitter.Emit(compiled.Document!);

        Assert.Contains(codeArtifacts, a => a.FileName == "Tasks.TaskService.Catalog.g.cs");
        Assert.Contains(codeArtifacts, a => a.FileName == "Tasks.Wirings.g.cs");
        Assert.Contains(xunitArtifacts, a => a.FileName == "Tasks.TaskService.Tests.g.cs");
        Assert.Contains("Retention policy undecided.", docsArtifacts[0].Content, StringComparison.Ordinal);
        Assert.Contains("## Declared and Not Built", docsArtifacts[0].Content, StringComparison.Ordinal);
        Assert.Contains("completeFromList", docsArtifacts[0].Content, StringComparison.Ordinal);

        var trees = codeArtifacts.Concat(xunitArtifacts)
            .Select(a => CSharpSyntaxTree.ParseText(a.Content, path: a.FileName))
            .ToArray();
        var compilation = CSharpCompilation.Create(
            "ServiceCatalogCompileCheck",
            trees,
            GetCoreMetadataReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    }

    [Fact]
    public void LivingDocsEmitterProducesMermaidInitialFinalAndWireValues()
    {
        string invoicePath = Path.Combine(GrammarParityTests.FindRepoRoot(), "examples", "kernel-dsl-v1.3", "invoice.dsl");
        CompilationResult compiled = KernelDslParser.Compile(File.ReadAllText(invoicePath), invoicePath);
        Assert.True(compiled.Success);

        var docs = LivingDocsEmitter.Emit(compiled.Document!);
        string md = Assert.Single(docs).Content;

        Assert.Contains("```mermaid\nstateDiagram-v2", md, StringComparison.Ordinal);
        Assert.Contains("[*] --> Draft", md, StringComparison.Ordinal);
        Assert.Contains("Paid --> [*]", md, StringComparison.Ordinal);
        Assert.Contains("Void --> [*]", md, StringComparison.Ordinal);
        Assert.Contains("Draft : Draft (\"draft\")", md, StringComparison.Ordinal);
        Assert.DoesNotContain("\r\n", md, StringComparison.Ordinal);
    }

    [Fact]
    public void CliCheckAndEmitCommandsSucceedEndToEnd()
    {
        string examplesDir = Path.Combine(GrammarParityTests.FindRepoRoot(), "examples", "kernel-dsl-v1.3");
        string tempOut = Path.Combine(Path.GetTempPath(), $"kernel-dsl-cli-{Guid.NewGuid():N}");
        try
        {
            var stdout = new StringWriter();
            var stderr = new StringWriter();
            Assert.Equal(0, Everapp.KernelDsl.Cli.Program.Run(new[] { "check", examplesDir }, stdout, stderr));
            Assert.Contains("3 Kernel DSL v1.3 file(s) checked, 0 error(s)", stdout.ToString(), StringComparison.Ordinal);

            Assert.Equal(0, Everapp.KernelDsl.Cli.Program.Run(new[] { "emit-code", examplesDir, "--out", Path.Combine(tempOut, "code") }, stdout, stderr));
            Assert.Equal(0, Everapp.KernelDsl.Cli.Program.Run(new[] { "emit-tests", examplesDir, "--out", Path.Combine(tempOut, "tests-xunit"), "--framework", "xunit" }, stdout, stderr));
            Assert.Equal(0, Everapp.KernelDsl.Cli.Program.Run(new[] { "emit-tests", examplesDir, "--out", Path.Combine(tempOut, "tests-nunit"), "--framework", "nunit" }, stdout, stderr));
            Assert.Equal(0, Everapp.KernelDsl.Cli.Program.Run(new[] { "emit-docs", examplesDir, "--out", Path.Combine(tempOut, "docs") }, stdout, stderr));

            Assert.True(File.Exists(Path.Combine(tempOut, "code", "Billing.Invoice.g.cs")));
            Assert.True(File.Exists(Path.Combine(tempOut, "tests-xunit", "Billing.Invoice.Tests.g.cs")));
            Assert.True(File.Exists(Path.Combine(tempOut, "tests-nunit", "Billing.Invoice.Tests.g.cs")));
            Assert.True(File.Exists(Path.Combine(tempOut, "docs", "Tot.md")));
        }
        finally
        {
            if (Directory.Exists(tempOut))
            {
                Directory.Delete(tempOut, recursive: true);
            }
        }
    }

    [Fact]
    public void PascalCaseCollisionsInStatesTriggersGuardsActionsEventsModelsAndServicesCompileCleanly()
    {
        const string collidingDsl = """
            domain D {
                level domain {
                    model foo_bar {
                        states { foo_bar, fooBar, FooBar }
                        initial foo_bar
                        transitions {
                            foo_bar -> fooBar on go_now
                                if check_ok
                                emits item_done
                                do run_step
                            fooBar -> FooBar on goNow
                                if checkOk
                                emits itemDone
                                do runStep
                        }
                    }
                    model fooBar {
                        states { alpha_one, alphaOne }
                        initial alpha_one
                        transitions {
                            alpha_one -> alphaOne on move
                        }
                    }
                    service order_svc {
                        operation run_job status not-built reason "Pending."
                        operation runJob status not-built reason "Also pending."
                    }
                    service orderSvc {
                        operation ping
                    }
                }
            }
            """;

        CompilationResult compiled = KernelDslParser.Compile(collidingDsl, "colliding.dsl");
        Assert.True(compiled.Success, string.Join("\n", compiled.Diagnostics.Select(d => d.FormatMsBuild())));

        var codeArtifacts = CSharpCodeEmitter.Emit(compiled.Document!);
        var xunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.XUnit);

        // All emitted file names must be distinct even on case-insensitive filesystems (Windows NTFS / Roslyn AddSource).
        var uniqueFileNames = new HashSet<string>(codeArtifacts.Select(a => a.FileName), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(codeArtifacts.Count, uniqueFileNames.Count);

        // Compile generated C# code + generated xUnit tests together via Roslyn — must succeed with 0 CS0102/CS0111 errors.
        var trees = codeArtifacts.Concat(xunitArtifacts)
            .Select(a => CSharpSyntaxTree.ParseText(a.Content, path: a.FileName))
            .ToArray();
        var compilation = CSharpCompilation.Create(
            "CollisionCompileCheck",
            trees,
            GetCoreMetadataReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));

        // Also run through Roslyn IIncrementalGenerator directly to verify 0 diagnostics & unique hintNames.
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: new[] { new KernelDslIncrementalGenerator().AsSourceGenerator() },
            additionalTexts: new AdditionalText[] { new InMemoryAdditionalText("colliding.dsl", collidingDsl) });
        var baseComp = CSharpCompilation.Create(
            "CollisionGenCheck",
            Array.Empty<SyntaxTree>(),
            GetCoreMetadataReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        driver.RunGeneratorsAndUpdateCompilation(baseComp, out Compilation outputComp, out ImmutableArray<Diagnostic> genDiags);
        Assert.Empty(genDiags);
        Assert.Empty(outputComp.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void TriggerMethodsCollidingWithGuardAndActionMembersCompileCleanly()
    {
        // Repro 1 from PR #6 re-review (+ all guard/action prefix collision classes).
        const string dsl = """
            domain D {
                level l {
                    model M {
                        states { a, b }
                        initial a
                        transitions {
                            a -> b on guard_foo
                                if foo
                                do bar
                            b -> a on on_check_foo
                                if foo
                            a -> a on evaluate_foo
                                if foo
                            b -> b on action_bar
                                do bar
                            a -> b on on_do_bar
                                do bar
                            b -> a on invoke_bar
                                do bar
                        }
                    }
                }
            }
            """;

        AssertCompilesEndToEndThroughCodeEmitterTestsAndSourceGenerator(dsl, "trigger-guard-collision.dsl");
    }

    [Fact]
    public void ModelNamesCollidingWithGeneratedHelperTypesCompileCleanly()
    {
        // Repro 2 from PR #6 re-review (+ enum, extension, service catalog, event, and wiring helper collisions).
        const string dsl = """
            domain D {
                level l {
                    model Foo {
                        states { a, b }
                        initial a
                        transitions {
                            a -> b on go
                                emits FooTransitionRule, FooStateExtensions
                        }
                    }
                    model FooTransitionRule {
                        states { x }
                        initial x
                    }
                    model FooState {
                        states { y }
                        initial y
                    }
                    model BarCatalog {
                        states { z }
                        initial z
                    }
                    service Bar {
                        operation list returns (id: Int)
                        operation use(id: Int) status not-built reason "Pending."
                    }
                }
                wiring DWiringDescriptor {
                    from Bar.list.id
                    to   Bar.use.id
                }
            }
            """;

        AssertCompilesEndToEndThroughCodeEmitterTestsAndSourceGenerator(dsl, "helper-type-collision.dsl");
    }

    [Fact]
    public void CrossFileDomainCollisionsAreCoordinatedInCliAndSourceGenerator()
    {
        // Repro 1 from PR #6 re-review (+ identical domain name across two files).
        const string aDsl = """
            domain foo_bar {
              level l {
                model M {
                  states { a }
                  initial a
                }
              }
            }
            """;
        const string bDsl = """
            domain fooBar {
              level l {
                model M {
                  states { b }
                  initial b
                }
              }
            }
            """;
        const string cDsl = """
            domain fooBar {
              level l {
                model M {
                  states { c }
                  initial c
                }
              }
            }
            """;

        // 1. CLI directory emission must write all distinct files without overwriting.
        string tempRoot = Path.Combine(Path.GetTempPath(), $"kernel-dsl-crossfile-{Guid.NewGuid():N}");
        try
        {
            string inDir = Path.Combine(tempRoot, "in");
            string codeOut = Path.Combine(tempRoot, "code");
            string testsOut = Path.Combine(tempRoot, "tests");
            string docsOut = Path.Combine(tempRoot, "docs");
            Directory.CreateDirectory(inDir);
            File.WriteAllText(Path.Combine(inDir, "a.dsl"), aDsl);
            File.WriteAllText(Path.Combine(inDir, "b.dsl"), bDsl);
            File.WriteAllText(Path.Combine(inDir, "c.dsl"), cDsl);

            var stdout = new StringWriter();
            var stderr = new StringWriter();
            Assert.Equal(0, Everapp.KernelDsl.Cli.Program.Run(new[] { "emit-code", inDir, "--out", codeOut }, stdout, stderr));
            Assert.Equal(0, Everapp.KernelDsl.Cli.Program.Run(new[] { "emit-tests", inDir, "--out", testsOut }, stdout, stderr));
            Assert.Equal(0, Everapp.KernelDsl.Cli.Program.Run(new[] { "emit-docs", inDir, "--out", docsOut }, stdout, stderr));

            string[] codeFiles = Directory.GetFiles(codeOut, "*.g.cs");
            string[] testFiles = Directory.GetFiles(testsOut, "*.g.cs");
            string[] docFiles = Directory.GetFiles(docsOut, "*.md");
            Assert.Equal(6, codeFiles.Length);
            Assert.Equal(3, testFiles.Length);
            Assert.Equal(3, docFiles.Length);

            var cliTrees = codeFiles.Concat(testFiles)
                .Select(p => CSharpSyntaxTree.ParseText(File.ReadAllText(p), path: p))
                .ToArray();
            var cliComp = CSharpCompilation.Create(
                "CrossFileCliCompile",
                cliTrees,
                GetCoreMetadataReferences(),
                StrictCompilationOptions());
            using var ms = new MemoryStream();
            var emit = cliComp.Emit(ms);
            Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        // 2. Source generator across multiple .dsl files must emit all 6 trees with 0 diagnostics (no CS8785).
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: new[] { new KernelDslIncrementalGenerator().AsSourceGenerator() },
            additionalTexts: new AdditionalText[]
            {
                new InMemoryAdditionalText("models/a.dsl", aDsl),
                new InMemoryAdditionalText("models/b.dsl", bDsl),
                new InMemoryAdditionalText("models/c.dsl", cDsl)
            });
        var baseComp = CSharpCompilation.Create(
            "CrossFileSourceGenCheck",
            Array.Empty<SyntaxTree>(),
            GetCoreMetadataReferences(),
            StrictCompilationOptions());
        driver = driver.RunGeneratorsAndUpdateCompilation(baseComp, out Compilation outputComp, out ImmutableArray<Diagnostic> genDiags);
        Assert.Empty(genDiags);
        Assert.Equal(6, driver.GetRunResult().GeneratedTrees.Length);
        Assert.Empty(outputComp.GetDiagnostics().Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning));
    }

    [Fact]
    public void ReservedEnumMemberValueUnderscoresAvoidsCS0076()
    {
        // Repro 2 from PR #6 re-review.
        const string dsl = """
            domain D {
              level l {
                model M {
                  states { Value, value__ }
                  initial Value
                  transitions { Value -> value__ on go }
                }
              }
            }
            """;

        AssertCompilesEndToEndThroughCodeEmitterTestsAndSourceGenerator(dsl, "reserved-enum-value.dsl");
    }

    [Fact]
    public void FrameworkTypeNamesAndInheritedObjectMembersDoNotShadowOrHide()
    {
        // Repro 3 from PR #6 re-review (+ other System types and System.Object methods under WarningsAsErrors).
        const string dsl = """
            domain D {
              level l {
                model M {
                  states { a, b }
                  initial a
                  transitions {
                    a -> b on go
                      if ok
                      emits Action, Func, List, IReadOnlyList, InvalidOperationException, ArgumentOutOfRangeException, StringComparison, Array
                      do x
                    b -> a on to_string
                    a -> a on equals
                    b -> b on get_hash_code
                    a -> b on get_type
                  }
                }
              }
            }
            """;

        AssertCompilesEndToEndThroughCodeEmitterTestsAndSourceGenerator(dsl, "framework-shadowing.dsl");
    }

    [Fact]
    public void ModelNamedTestsDoesNotCollideWithGeneratedTestNamespace()
    {
        // Repro 1 from PR #6 re-review #3.
        const string dsl = """
            domain D {
              level l {
                model Tests {
                  states { a, b }
                  initial a
                  transitions { a -> b on go }
                }
              }
            }
            """;

        AssertCompilesEndToEndThroughCodeEmitterTestsAndSourceGenerator(dsl, "model-named-tests.dsl");
    }

    [Fact]
    public void ModelsNamedXunitAndNUnitDoNotShadowTestFrameworks()
    {
        // Repro 2 from PR #6 re-review #3 (both xUnit and NUnit).
        const string xunitDsl = """
            domain D {
              level l {
                model Xunit {
                  states { a, b }
                  initial a
                  transitions { a -> b on go }
                }
              }
            }
            """;
        AssertCompilesEndToEndThroughCodeEmitterTestsAndSourceGenerator(xunitDsl, "model-named-xunit.dsl");

        const string nunitDsl = """
            domain D {
              level l {
                model NUnit {
                  states { a, b }
                  initial a
                  transitions { a -> b on go }
                }
              }
            }
            """;
        const string nunitStub = """
            #nullable enable
            namespace NUnit.Framework
            {
                [global::System.AttributeUsage(global::System.AttributeTargets.Class)]
                public sealed class TestFixtureAttribute : global::System.Attribute { }
                [global::System.AttributeUsage(global::System.AttributeTargets.Method)]
                public sealed class TestAttribute : global::System.Attribute { }
                public static class Is
                {
                    public static object True => new object();
                    public static object Null => new object();
                    public static object Empty => new object();
                    public static object EqualTo(object? expected) => new object();
                    public static class Not
                    {
                        public static object EqualTo(object? expected) => new object();
                    }
                }
                public static class Has
                {
                    public static class Count
                    {
                        public static object EqualTo(int expected) => new object();
                    }
                }
                public static class Does
                {
                    public static object Contain(string expected) => new object();
                }
                public static class Assert
                {
                    public static void That(object? actual, object constraint) { }
                    public static T? Throws<T>(global::System.Action code) where T : global::System.Exception => null;
                }
            }
            """;

        CompilationResult compiled = KernelDslParser.Compile(nunitDsl, "model-named-nunit.dsl");
        Assert.True(compiled.Success);
        var codeArtifacts = CSharpCodeEmitter.Emit(compiled.Document!);
        var nunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.NUnit);

        var trees = codeArtifacts.Concat(nunitArtifacts)
            .Select(a => CSharpSyntaxTree.ParseText(a.Content, path: a.FileName))
            .Append(CSharpSyntaxTree.ParseText(nunitStub, path: "NUnitStub.cs"))
            .ToArray();
        var compilation = CSharpCompilation.Create(
            "NUnitShadowCheck",
            trees,
            GetCoreMetadataReferences(),
            StrictCompilationOptions());
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
    }

    [Fact]
    public void Section52CoverageTestsNonInitialStatesComplexGuardsTriggerParamsAndExecutesAllGeneratedTests()
    {
        // Repro 3 from PR #6 re-review #3: multi-hop transitions, complex guard `if amount > 0`,
        // `else` fallback, trigger parameter `pay(amount)`, and final-state refusal.
        const string dsl = """
            domain Billing2 {
              level l {
                model Order {
                  states { a, b, c, closed }
                  initial a
                  final closed
                  transitions {
                    a -> b on go
                    b -> c on pay(amount)
                      if amount > 0
                      else b
                      emits OrderPaid
                    * -> closed on cancel
                  }
                }
              }
            }
            """;

        CompilationResult compiled = KernelDslParser.Compile(dsl, "section52.dsl");
        Assert.True(compiled.Success, string.Join("\n", compiled.Diagnostics.Select(d => d.FormatMsBuild())));

        var codeArtifacts = CSharpCodeEmitter.Emit(compiled.Document!);
        var xunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.XUnit);

        string orderCode = codeArtifacts.Single(a => a.FileName.EndsWith(".Order.g.cs", StringComparison.Ordinal)).Content;
        string orderTests = xunitArtifacts.Single().Content;

        // 1. Trigger parameter `amount` is required in the generated method signature (and explicitly passed as `null` in generated tests).
        Assert.Contains("public OrderState Pay(object? amount)", orderCode, StringComparison.Ordinal);
        Assert.Contains("sut.Pay(null)", orderTests, StringComparison.Ordinal);

        // 2. Complex guard `amount > 0` generates a real guard property & runtime check (not silently omitted).
        Assert.Contains("GuardAmountGt0", orderCode, StringComparison.Ordinal);

        // 3. Non-initial transition `b -> c on pay`, its false-guard branch, wildcard transitions, and final-state refusals are all tested.
        Assert.Contains("Transition_1_A_To_B_On_Go_Succeeds", orderTests, StringComparison.Ordinal);
        Assert.Contains("Transition_2_B_To_C_On_Pay_Succeeds", orderTests, StringComparison.Ordinal);
        Assert.Contains("Transition_2_B_On_Pay_WhenGuardFalse", orderTests, StringComparison.Ordinal);
        Assert.Contains("FinalState_Closed_Refuses_Go", orderTests, StringComparison.Ordinal);
        Assert.Contains("FinalState_Closed_Refuses_Pay", orderTests, StringComparison.Ordinal);
        Assert.Contains("FinalState_Closed_Refuses_Cancel", orderTests, StringComparison.Ordinal);

        // 4. Compile generated production code + generated xUnit tests into an assembly and EXECUTE EVERY generated [Fact]!
        var trees = codeArtifacts.Concat(xunitArtifacts)
            .Select(a => CSharpSyntaxTree.ParseText(a.Content, path: a.FileName))
            .ToArray();
        var compilation = CSharpCompilation.Create(
            "Section52RuntimeExecCheck",
            trees,
            GetCoreMetadataReferences(),
            StrictCompilationOptions());
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));

        var asm = System.Reflection.Assembly.Load(ms.ToArray());
        Type testType = asm.GetType("Everapp.Generated.Billing2.Tests.OrderGeneratedTests")!;
        object instance = Activator.CreateInstance(testType)!;
        var factMethods = testType.GetMethods()
            .Where(m => m.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
            .ToList();
        Assert.True(factMethods.Count >= 11, $"Expected >= 11 generated tests, got {factMethods.Count}.");
        foreach (var method in factMethods)
        {
            method.Invoke(instance, null);
        }
    }

    [Fact]
    public void RepeatedActionInSingleTransitionExecutesGeneratedTestsCleanly()
    {
        // Repro 1 from PR #6 re-review #4: `a -> b on go do x, x` must attach one handler and assert 2 invocations.
        const string dsl = """
            domain RepeatAct {
              level l {
                model M {
                  states { a, b }
                  initial a
                  transitions {
                    a -> b on go do x, x
                  }
                }
              }
            }
            """;

        CompilationResult compiled = KernelDslParser.Compile(dsl, "repeat-action.dsl");
        Assert.True(compiled.Success, string.Join("\n", compiled.Diagnostics.Select(d => d.FormatMsBuild())));

        var codeArtifacts = CSharpCodeEmitter.Emit(compiled.Document!);
        var xunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.XUnit);
        string testSource = xunitArtifacts.Single().Content;
        Assert.Contains("global::Xunit.Assert.Equal(2, actionCount_0);", testSource, StringComparison.Ordinal);

        var trees = codeArtifacts.Concat(xunitArtifacts)
            .Select(a => CSharpSyntaxTree.ParseText(a.Content, path: a.FileName))
            .ToArray();
        var compilation = CSharpCompilation.Create(
            "RepeatActionExecCheck",
            trees,
            GetCoreMetadataReferences(),
            StrictCompilationOptions());
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));

        var asm = System.Reflection.Assembly.Load(ms.ToArray());
        Type testType = asm.GetType("Everapp.Generated.RepeatAct.Tests.MGeneratedTests")!;
        object instance = Activator.CreateInstance(testType)!;
        var factMethods = testType.GetMethods()
            .Where(m => m.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
            .ToList();
        Assert.Equal(3, factMethods.Count);
        foreach (var method in factMethods)
        {
            method.Invoke(instance, null);
        }
    }

    [Fact]
    public void TriggerParametersFlowToGuardsAndCurrentTriggerArguments()
    {
        // Repro 3 from PR #6 re-review #4: trigger parameters must reach guard delegates and CurrentTriggerArguments,
        // never be discarded with `_ = amount;`.
        const string dsl = """
            domain PayArgs {
              level l {
                model Order {
                  states { a, b, c }
                  initial a
                  transitions {
                    a -> b on go
                    b -> c on pay(amount)
                      if amount > 0
                      else b
                      emits OrderPaid
                      do record_payment
                  }
                }
              }
            }
            """;

        CompilationResult compiled = KernelDslParser.Compile(dsl, "pay-args.dsl");
        Assert.True(compiled.Success, string.Join("\n", compiled.Diagnostics.Select(d => d.FormatMsBuild())));

        var codeArtifacts = CSharpCodeEmitter.Emit(compiled.Document!);
        string orderCode = codeArtifacts.Single(a => a.FileName.EndsWith(".Order.g.cs", StringComparison.Ordinal)).Content;
        Assert.DoesNotContain("_ = amount;", orderCode, StringComparison.Ordinal);
        Assert.Contains("GuardAmountGt0WithArgs", orderCode, StringComparison.Ordinal);
        Assert.Contains("CurrentTriggerArguments", orderCode, StringComparison.Ordinal);

        var trees = codeArtifacts
            .Select(a => CSharpSyntaxTree.ParseText(a.Content, path: a.FileName))
            .ToArray();
        var compilation = CSharpCompilation.Create(
            "PayArgsRuntimeCheck",
            trees,
            GetCoreMetadataReferences(),
            StrictCompilationOptions());
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));

        var asm = System.Reflection.Assembly.Load(ms.ToArray());
        Type orderType = asm.GetType("Everapp.Generated.PayArgs.Order")!;
        Type stateType = asm.GetType("Everapp.Generated.PayArgs.OrderState")!;
        object stateB = Enum.Parse(stateType, "B");
        object stateC = Enum.Parse(stateType, "C");
        object order = Activator.CreateInstance(orderType, stateB)!;

        // Wire argument-aware guard: allow only when amount > 0
        Func<IReadOnlyDictionary<string, object?>, bool> guard =
            args => args.TryGetValue("amount", out object? val) && val is int a && a > 0;
        orderType.GetProperty("GuardAmountGt0WithArgs")!.SetValue(order, guard);

        // Wire action to verify CurrentTriggerArguments is visible and truly read-only during action execution too
        object? observedAmountInAction = null;
        bool actionArgsIsMutableDict = true;
        bool actionArgsMutateThrew = false;
        Action action = () =>
        {
            var curArgs = (IReadOnlyDictionary<string, object?>)orderType.GetProperty("CurrentTriggerArguments")!.GetValue(order)!;
            observedAmountInAction = curArgs["amount"];
            actionArgsIsMutableDict = curArgs is Dictionary<string, object?>;
            try
            {
                ((IDictionary<string, object?>)curArgs).Add("tampered", 1);
            }
            catch (NotSupportedException)
            {
                actionArgsMutateThrew = true;
            }
        };
        orderType.GetProperty("ActionRecordPayment")!.SetValue(order, action);

        var payMethod = orderType.GetMethod("Pay")!;
        var payParams = payMethod.GetParameters();
        Assert.Single(payParams);
        Assert.False(payParams[0].HasDefaultValue, "Required DSL trigger parameter 'amount' must not have a default value.");

        // Calling Pay() without its required parameter must fail C# compilation with CS7036.
        var missingArgComp = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
            "public static class BadCaller { public static void Call() { var o = new Everapp.Generated.PayArgs.Order(); o.Pay(); } }",
            path: "BadCaller.cs"));
        Assert.Contains(missingArgComp.GetDiagnostics(), d => d.Id == "CS7036");

        // Initial empty CurrentTriggerArguments must be a true read-only wrapper (not castable to mutable Dictionary).
        var initialArgs = (IReadOnlyDictionary<string, object?>)orderType.GetProperty("CurrentTriggerArguments")!.GetValue(order)!;
        Assert.Empty(initialArgs);
        Assert.False(initialArgs is Dictionary<string, object?>);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, object?>)initialArgs).Add("tampered", 1));

        // 1. Pay(0) -> guard returns false -> falls back to B, 0 events emitted, action not run
        object nextZero = payMethod.Invoke(order, new object?[] { 0 })!;
        Assert.Equal(stateB, nextZero);
        var eventsAfterZero = (System.Collections.ICollection)orderType.GetProperty("EmittedEvents")!.GetValue(order)!;
        Assert.Empty(eventsAfterZero);
        Assert.Null(observedAmountInAction);

        // 2. Pay(50) -> guard returns true -> transitions to C, emits OrderPaid, action sees read-only amount == 50
        object nextPositive = payMethod.Invoke(order, new object?[] { 50 })!;
        Assert.Equal(stateC, nextPositive);
        var eventsAfterPositive = (System.Collections.ICollection)orderType.GetProperty("EmittedEvents")!.GetValue(order)!;
        Assert.Single(eventsAfterPositive);
        Assert.Equal(50, observedAmountInAction);
        Assert.False(actionArgsIsMutableDict);
        Assert.True(actionArgsMutateThrew);

        // 3. After trigger completes, CurrentTriggerArguments is restored to the read-only empty instance
        var postCallArgs = (IReadOnlyDictionary<string, object?>)orderType.GetProperty("CurrentTriggerArguments")!.GetValue(order)!;
        Assert.Empty(postCallArgs);
        Assert.False(postCallArgs is Dictionary<string, object?>);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, object?>)postCallArgs).Add("tampered", 1));
    }

    [Fact]
    public void HeterogeneousTriggerParametersKeepRequiredFirstAndOptionalLast()
    {
        // When a trigger has parameters declared on only some rows (`reason`) and others on every row (`id`),
        // required params are emitted first without defaults and subset-only params follow with `= null` (no CS1737).
        const string dsl = """
            domain MixedParams {
              level l {
                model Workflow {
                  states { a, b, c }
                  initial a
                  transitions {
                    a -> b on step(reason, id)
                    b -> c on step(id)
                  }
                }
              }
            }
            """;

        CompilationResult compiled = KernelDslParser.Compile(dsl, "mixed-params.dsl");
        Assert.True(compiled.Success, string.Join("\n", compiled.Diagnostics.Select(d => d.FormatMsBuild())));

        var codeArtifacts = CSharpCodeEmitter.Emit(compiled.Document!);
        var xunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.XUnit);
        string wfCode = codeArtifacts.Single(a => a.FileName.EndsWith(".Workflow.g.cs", StringComparison.Ordinal)).Content;
        Assert.Contains("public WorkflowState Step(object? id, object? reason = null)", wfCode, StringComparison.Ordinal);

        var trees = codeArtifacts.Concat(xunitArtifacts)
            .Select(a => CSharpSyntaxTree.ParseText(a.Content, path: a.FileName))
            .ToArray();
        var compilation = CSharpCompilation.Create(
            "MixedParamsCheck",
            trees,
            GetCoreMetadataReferences(),
            StrictCompilationOptions());
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));

        var asm = System.Reflection.Assembly.Load(ms.ToArray());
        Type testType = asm.GetType("Everapp.Generated.MixedParams.Tests.WorkflowGeneratedTests")!;
        object instance = Activator.CreateInstance(testType)!;
        var factMethods = testType.GetMethods()
            .Where(m => m.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
            .ToList();
        Assert.Equal(4, factMethods.Count);
        foreach (var method in factMethods)
        {
            method.Invoke(instance, null);
        }
    }

    [Fact]
    public void GeneratedXUnitTestsAvoidXUnit2013CountAssertions()
    {
        // Non-blocking observation from PR #6 re-review #4: emitted xUnit tests must use Assert.Empty / Assert.Single
        // rather than Assert.Equal(0, *.Count) / Assert.Equal(1, *.Count) so xUnit2013 never triggers under TreatWarningsAsErrors.
        const string dsl = """
            domain XUnitClean {
              level l {
                model SingleTransition {
                  states { a, b }
                  initial a
                  transitions {
                    a -> b on go if ok else a emits EvOne
                  }
                }
                model MultiEvent {
                  states { x, y }
                  initial x
                  transitions {
                    x -> y on run emits EvA, EvB
                    y -> x on back
                  }
                }
              }
            }
            """;

        CompilationResult compiled = KernelDslParser.Compile(dsl, "xunit2013.dsl");
        Assert.True(compiled.Success, string.Join("\n", compiled.Diagnostics.Select(d => d.FormatMsBuild())));

        var xunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.XUnit);
        string singleTests = xunitArtifacts.Single(a => a.FileName.Contains("SingleTransition", StringComparison.Ordinal)).Content;
        string multiTests = xunitArtifacts.Single(a => a.FileName.Contains("MultiEvent", StringComparison.Ordinal)).Content;

        // SingleTransition: 1 transition -> Assert.Single(TransitionTable); 1 emitted event -> Assert.Single(EmittedEvents); else branch -> Assert.Empty(EmittedEvents)
        Assert.Contains("global::Xunit.Assert.Single(global::Everapp.Generated.XUnitClean.SingleTransition.TransitionTable);", singleTests, StringComparison.Ordinal);
        Assert.Contains("global::Xunit.Assert.Single(sut.EmittedEvents);", singleTests, StringComparison.Ordinal);
        Assert.Contains("global::Xunit.Assert.Empty(sut.EmittedEvents);", singleTests, StringComparison.Ordinal);
        Assert.DoesNotContain("Assert.Equal(0,", singleTests, StringComparison.Ordinal);
        Assert.DoesNotContain("Assert.Equal(1,", singleTests, StringComparison.Ordinal);

        // MultiEvent: 2 transitions & 2 emitted events -> Assert.Equal(2, *.Count) is valid (not flagged by xUnit2013)
        Assert.Contains("global::Xunit.Assert.Equal(2, global::Everapp.Generated.XUnitClean.MultiEvent.TransitionTable.Count);", multiTests, StringComparison.Ordinal);
        Assert.Contains("global::Xunit.Assert.Equal(2, sut.EmittedEvents.Count);", multiTests, StringComparison.Ordinal);
        Assert.DoesNotContain("Assert.Equal(0,", multiTests, StringComparison.Ordinal);
        Assert.DoesNotContain("Assert.Equal(1,", multiTests, StringComparison.Ordinal);
    }

    private static void AssertCompilesEndToEndThroughCodeEmitterTestsAndSourceGenerator(string dsl, string fileName)
    {
        CompilationResult compiled = KernelDslParser.Compile(dsl, fileName);
        Assert.True(compiled.Success, string.Join("\n", compiled.Diagnostics.Select(d => d.FormatMsBuild())));

        var codeArtifacts = CSharpCodeEmitter.Emit(compiled.Document!);
        var xunitArtifacts = TestSuiteEmitter.Emit(compiled.Document!, TestFrameworkKind.XUnit);

        var uniqueCodeFiles = new HashSet<string>(codeArtifacts.Select(a => a.FileName), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(codeArtifacts.Count, uniqueCodeFiles.Count);

        var uniqueTestFiles = new HashSet<string>(xunitArtifacts.Select(a => a.FileName), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(xunitArtifacts.Count, uniqueTestFiles.Count);

        var trees = codeArtifacts.Concat(xunitArtifacts)
            .Select(a => CSharpSyntaxTree.ParseText(a.Content, path: a.FileName))
            .ToArray();
        var compilation = CSharpCompilation.Create(
            "EndToEndCollisionCheck",
            trees,
            GetCoreMetadataReferences(),
            StrictCompilationOptions());
        using var ms = new MemoryStream();
        var emit = compilation.Emit(ms);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: new[] { new KernelDslIncrementalGenerator().AsSourceGenerator() },
            additionalTexts: new AdditionalText[] { new InMemoryAdditionalText(fileName, dsl) });
        var baseComp = CSharpCompilation.Create(
            "EndToEndSourceGenCheck",
            Array.Empty<SyntaxTree>(),
            GetCoreMetadataReferences(),
            StrictCompilationOptions());
        driver.RunGeneratorsAndUpdateCompilation(baseComp, out Compilation outputComp, out ImmutableArray<Diagnostic> genDiags);
        Assert.Empty(genDiags);
        Assert.Empty(outputComp.GetDiagnostics().Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning));
    }
}
