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
        Assert.Contains("[TestFixture]", nunitArtifacts[0].Content, StringComparison.Ordinal);
        Assert.Contains("[Test]", nunitArtifacts[0].Content, StringComparison.Ordinal);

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
}
