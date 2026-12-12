using System.Text;
using Everapp.KernelDsl;

namespace Everapp.KernelDsl.Cli;

/// <summary>
/// Pure-.NET CLI for Kernel DSL v1.3:
///   kernel-dsl check      &lt;file-or-dir&gt;
///   kernel-dsl emit-code  &lt;file-or-dir&gt; --out &lt;dir&gt; [--namespace &lt;ns&gt;]
///   kernel-dsl emit-tests &lt;file-or-dir&gt; --out &lt;dir&gt; [--framework xunit|nunit] [--namespace &lt;ns&gt;]
///   kernel-dsl emit-docs  &lt;file-or-dir&gt; --out &lt;dir&gt;
/// </summary>
public static class Program
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length < 2 || args[0] is "-h" or "--help")
        {
            PrintUsage(stdout);
            return args.Length > 0 && args[0] is "-h" or "--help" ? 0 : 1;
        }

        string command = args[0];
        string inputPath = args[1];
        string? outDir = ReadOption(args, "--out");
        string? rootNamespace = ReadOption(args, "--namespace");
        string? frameworkArg = ReadOption(args, "--framework");

        IReadOnlyList<string> files = ResolveInputFiles(inputPath);
        if (files.Count == 0)
        {
            stderr.WriteLine($"No .dsl files found at '{inputPath}'.");
            return 1;
        }

        var documents = new List<KernelDocument>();
        int errorCount = 0;

        foreach (string file in files)
        {
            string source = File.ReadAllText(file, Encoding.UTF8);
            CompilationResult result = KernelDslParser.Compile(source, file);
            foreach (KernelDiagnostic diag in result.Diagnostics)
            {
                stderr.WriteLine(diag.FormatMsBuild());
                if (diag.Severity == KernelDiagnosticSeverity.Error)
                {
                    errorCount++;
                }
            }
            if (result.Success && result.Document is not null)
            {
                documents.Add(result.Document);
            }
        }

        if (errorCount > 0)
        {
            stderr.WriteLine($"FAILED: {files.Count} file(s) checked, {errorCount} error(s).");
            return 1;
        }

        if (command == "check")
        {
            stdout.WriteLine($"OK: {files.Count} Kernel DSL v1.3 file(s) checked, 0 error(s).");
            return 0;
        }

        if (string.IsNullOrWhiteSpace(outDir))
        {
            stderr.WriteLine($"Command '{command}' requires '--out <directory>'.");
            return 1;
        }

        Directory.CreateDirectory(outDir);
        var emitOptions = new EmitOptions(rootNamespace);
        int written = 0;

        foreach (KernelDocument doc in documents)
        {
            IReadOnlyList<GeneratedArtifact> artifacts = command switch
            {
                "emit-code" => CSharpCodeEmitter.Emit(doc, emitOptions),
                "emit-tests" => TestSuiteEmitter.Emit(doc, ParseFramework(frameworkArg), emitOptions),
                "emit-docs" => LivingDocsEmitter.Emit(doc),
                _ => throw new ArgumentException($"Unknown command '{command}'.")
            };

            foreach (GeneratedArtifact artifact in artifacts)
            {
                string dest = Path.Combine(outDir, artifact.FileName);
                File.WriteAllText(dest, artifact.Content, Utf8NoBom);
                stdout.WriteLine($"wrote {dest}");
                written++;
            }
        }

        stdout.WriteLine($"OK: generated {written} file(s) from {files.Count} Kernel DSL v1.3 file(s).");
        return 0;
    }

    private static TestFrameworkKind ParseFramework(string? arg) =>
        string.Equals(arg, "nunit", StringComparison.OrdinalIgnoreCase)
            ? TestFrameworkKind.NUnit
            : TestFrameworkKind.XUnit;

    private static string? ReadOption(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }

    private static IReadOnlyList<string> ResolveInputFiles(string inputPath)
    {
        if (File.Exists(inputPath))
        {
            return new[] { Path.GetFullPath(inputPath) };
        }
        if (Directory.Exists(inputPath))
        {
            return Directory.GetFiles(inputPath, "*.dsl", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();
        }
        return Array.Empty<string>();
    }

    private static void PrintUsage(TextWriter output)
    {
        output.WriteLine("Kernel DSL v1.3 Pure-.NET Compiler CLI");
        output.WriteLine("  kernel-dsl check      <file-or-dir>");
        output.WriteLine("  kernel-dsl emit-code  <file-or-dir> --out <dir> [--namespace <ns>]");
        output.WriteLine("  kernel-dsl emit-tests <file-or-dir> --out <dir> [--framework xunit|nunit] [--namespace <ns>]");
        output.WriteLine("  kernel-dsl emit-docs  <file-or-dir> --out <dir>");
    }
}
