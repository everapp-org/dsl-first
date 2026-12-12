using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Everapp.TaskApp.Tools;

/// <summary>
/// The gates: every rule of this project, as a program.
///
///     dotnet run --project src/TaskApp -- gates     # exit 0 when every gate holds, 1 otherwise
///
/// Each gate is DECLARED in model/gates.yaml (what it refuses, its kind, the
/// population it must read, a planted failure) and IMPLEMENTED here as one
/// method. The gate `gates-declared` compares the two lists in both directions.
/// </summary>
public static class Gates
{
    public sealed record Item(string Key, string Message);

    public sealed record Result(int Read, IReadOnlyList<Item> Items);

    public sealed record Report(IReadOnlyList<string> Lines, IReadOnlyList<string> Failures);

    private delegate Result Gate(Context ctx);

    private static readonly IReadOnlySet<string> Kinds = new HashSet<string>(StringComparer.Ordinal) { "hard", "ratchet", "report" };
    private static readonly IReadOnlySet<string> Registration = new HashSet<string>(StringComparer.Ordinal)
    {
        "RegisterHandler", "RegisterSubscriber", "RegisterMiddleware"
    };
    private const string Sources = "src/TaskApp";
    private const string LegalRegistrationSite = Sources + "/Interpreter.cs";

    private static readonly SortedDictionary<string, Gate> GateTable = new(StringComparer.Ordinal)
    {
        ["handler-resolves"] = HandlerResolves,
        ["single-registration-site"] = SingleRegistrationSite,
        ["event-declared"] = EventDeclared,
        ["wiring-typed"] = WiringTyped,
        ["not-built-stated"] = NotBuiltStated,
        ["vocabulary"] = Vocabulary,
        ["described"] = Described,
        ["not-built-count"] = NotBuiltCount,
        ["docs-fresh"] = DocsFresh,
        ["gates-declared"] = GatesDeclared
    };

    private sealed record Context(
        string Root,
        Model Model,
        IReadOnlyDictionary<string, object?> Language,
        IReadOnlyDictionary<string, object?> Gates)
    {
        public static Context Read(string root)
        {
            string baseDir = string.IsNullOrEmpty(root) ? "." : root;
            return new Context(
                baseDir,
                Model.Load(baseDir),
                Model.ReadYaml(Path.Combine(baseDir, "model/language.yaml")),
                Model.Map(Model.ReadYaml(Path.Combine(baseDir, "model/gates.yaml")).GetValueOrDefault("gates")));
        }
    }

    // ------------------------------------------------------------------------
    // The gates
    // ------------------------------------------------------------------------

    private static Result HandlerResolves(Context ctx)
    {
        int read = 0;
        var items = new List<Item>();
        foreach (var operation in ctx.Model.Operations())
        {
            if (!Model.Built.Contains(operation.Status()))
            {
                continue;
            }
            read++;
            string pointer = Model.Text(operation.Declaration.GetValueOrDefault("handled_by"));
            Type[] shape = Interpreter.Shape(operation.Level);
            bool found = false;
            string[] parts = pointer.Split('#', 2);
            if (parts.Length == 2)
            {
                Type? type = typeof(Interpreter).Assembly.GetType(parts[0]);
                MethodInfo? method = type?.GetMethod(parts[1], BindingFlags.Public | BindingFlags.Static, shape);
                found = method is not null && method.IsStatic;
            }
            if (!found)
            {
                var names = Interpreter.ShapeNames(operation.Level);
                items.Add(new Item(
                    operation.Name,
                    $"{operation.Name}: handled_by '{pointer}' is not a public static method that takes ({string.Join(", ", names)}). Write the method, or correct the pointer."));
            }
        }
        return new Result(read, items);
    }

    /// <summary>
    /// Reads the SOURCE with the Roslyn C# syntax parser (`CSharpSyntaxTree.ParseText`).
    /// It does not compile, so a comment or a string that holds the name of a
    /// registration method is not a call.
    /// </summary>
    private static Result SingleRegistrationSite(Context ctx)
    {
        string sourceRoot = Path.Combine(ctx.Root, Sources);
        var files = Directory.Exists(sourceRoot)
            ? Directory.GetFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
                .Where(p => !Path.GetRelativePath(sourceRoot, p)
                    .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Any(seg => seg is "bin" or "obj"))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList()
            : [];
        var items = new List<Item>();
        foreach (string file in files)
        {
            string relative = Path.GetRelativePath(ctx.Root, file).Replace('\\', '/');
            if (relative == LegalRegistrationSite)
            {
                continue;
            }
            SyntaxTree tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file, Encoding.UTF8), path: relative);
            SyntaxNode rootNode = tree.GetRoot();
            foreach (var invocation in rootNode.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                string? calledName = invocation.Expression switch
                {
                    MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
                    IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
                    _ => null
                };
                if (calledName is not null && Registration.Contains(calledName))
                {
                    int line = tree.GetLineSpan(invocation.Span).StartLinePosition.Line + 1;
                    string where = $"{relative}:{line}";
                    items.Add(new Item(
                        where,
                        $"{where} calls {calledName}. Declare the operation in model/contexts/ and let the interpreter wire it."));
                }
            }
        }
        return new Result(files.Count, items);
    }

    private static Result EventDeclared(Context ctx)
    {
        var declared = new HashSet<string>(ctx.Model.Events().Keys, StringComparer.Ordinal);
        int read = 0;
        var items = new List<Item>();
        foreach (var operation in ctx.Model.Operations())
        {
            var named = new List<string>(Model.Strings(operation.Declaration.GetValueOrDefault("emits")));
            if (operation.Level == "subscribers")
            {
                named.Add(Model.Text(operation.Declaration.GetValueOrDefault("pattern")));
            }
            foreach (string eventName in named)
            {
                read++;
                if (!declared.Contains(eventName))
                {
                    items.Add(new Item(
                        $"{operation.Name}->{eventName}",
                        $"{operation.Name} names the event '{eventName}', and no context declares it. Add it under `events:` with its payload."));
                }
            }
        }
        return new Result(read, items);
    }

    private static Result WiringTyped(Context ctx)
    {
        var catalogue = new Dictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.Ordinal);
        foreach (var operation in ctx.Model.Operations(["commands", "queries"]))
        {
            catalogue[operation.Name] = operation.Declaration;
        }
        int read = 0;
        var items = new List<Item>();
        foreach (var wiring in ctx.Model.Wirings())
        {
            read++;
            string label = Model.Text(wiring.GetValueOrDefault("name"));
            string from = Model.Text(wiring.GetValueOrDefault("from"));
            string to = Model.Text(wiring.GetValueOrDefault("to"));
            if (!catalogue.TryGetValue(from, out var source) || !catalogue.TryGetValue(to, out var target))
            {
                items.Add(new Item(label, $"wiring {label}: '{from}' and '{to}' must both be declared operations."));
                continue;
            }
            object? returned = source.ContainsKey("result_item")
                ? source.GetValueOrDefault("result_item")
                : source.GetValueOrDefault("result");
            if (returned is null)
            {
                items.Add(new Item(label, $"wiring {label}: '{from}' declares no result. A source must say what it returns."));
                continue;
            }
            string field = Model.Text(wiring.GetValueOrDefault("field"));
            string payloadField = Model.Text(wiring.GetValueOrDefault("payload_field"));
            object? gives = Model.Map(returned).GetValueOrDefault(field);
            object? takes = Model.Map(target.GetValueOrDefault("payload")).GetValueOrDefault(payloadField);
            if (gives is null || takes is null || !Equals(gives, takes))
            {
                items.Add(new Item(
                    label,
                    $"wiring {label}: {from}.{field} is {gives ?? "null"}, and {to}.{payloadField} is {takes ?? "null"}. Make the two declarations agree."));
            }
        }
        return new Result(read, items);
    }

    private static Result NotBuiltStated(Context ctx)
    {
        int read = 0;
        var items = new List<Item>();
        foreach (var operation in ctx.Model.Operations())
        {
            read++;
            string status = operation.Status();
            var declaration = operation.Declaration;
            if (!Model.Statuses.Contains(status))
            {
                var sorted = new SortedSet<string>(Model.Statuses, StringComparer.Ordinal);
                items.Add(new Item(operation.Name, $"{operation.Name}: status '{status}' is not one of [{string.Join(", ", sorted)}]."));
            }
            else if (status == "not-built"
                     && (string.IsNullOrEmpty(Model.Text(declaration.GetValueOrDefault("reason"))) || declaration.ContainsKey("handled_by")))
            {
                items.Add(new Item(operation.Name, $"{operation.Name}: a not-built operation gives a reason and names no handler."));
            }
        }
        return new Result(read, items);
    }

    private static IReadOnlyList<(string Identifier, string Where)> Identifiers(Context ctx)
    {
        var result = new List<(string, string)>();
        var levels = new List<string>(Model.Levels) { "events" };
        foreach (var (contextName, context) in ctx.Model.Contexts)
        {
            result.Add((contextName, $"context {contextName}"));
            foreach (string level in levels)
            {
                foreach (var (name, declaration) in Model.Map(context.GetValueOrDefault(level)))
                {
                    string where = $"{contextName}.{name}";
                    result.Add((name, where));
                    foreach (string key in new[] { "payload", "result", "result_item" })
                    {
                        foreach (string field in Model.Map(Model.Map(declaration).GetValueOrDefault(key)).Keys)
                        {
                            result.Add((field, $"{where} field {field}"));
                        }
                    }
                }
            }
        }
        foreach (var wiring in ctx.Model.Wirings())
        {
            string name = Model.Text(wiring.GetValueOrDefault("name"));
            result.Add((name, $"wiring {name}"));
        }
        return result;
    }

    private static Result Vocabulary(Context ctx)
    {
        var approved = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (term, entry) in Model.Map(ctx.Language.GetValueOrDefault("terms")))
        {
            foreach (string refused in Model.Strings(Model.Map(entry).GetValueOrDefault("refuses")))
            {
                approved[refused] = term;
            }
        }
        int read = 0;
        var items = new List<Item>();
        foreach (var (identifier, where) in Identifiers(ctx))
        {
            read++;
            foreach (string part in identifier.Split(['.', '_', '-']))
            {
                if (approved.TryGetValue(part, out string? replacement))
                {
                    items.Add(new Item(where, $"{where}: the word '{part}' is refused. Write '{replacement}' (model/language.yaml)."));
                }
            }
        }
        return new Result(read, items);
    }

    private static Result Described(Context ctx)
    {
        var named = new SortedDictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.Ordinal);
        foreach (var operation in ctx.Model.Operations())
        {
            named[operation.Name] = operation.Declaration;
        }
        foreach (var (name, declaration) in ctx.Model.Events())
        {
            named[name] = declaration;
        }
        var items = new List<Item>();
        foreach (var (name, declaration) in named)
        {
            if (string.IsNullOrWhiteSpace(Model.Text(declaration.GetValueOrDefault("description"))))
            {
                items.Add(new Item(name, $"{name} has no description."));
            }
        }
        return new Result(named.Count, items);
    }

    private static Result NotBuiltCount(Context ctx)
    {
        var all = ctx.Model.Operations();
        var items = all
            .Where(op => op.Status() == "not-built")
            .Select(op => new Item(op.Name, $"{op.Name} is declared and not built."))
            .ToList();
        return new Result(all.Count, items);
    }

    private static string NormalizeLineEndings(string text) => text.Replace("\r\n", "\n");

    private static Result DocsFresh(Context ctx)
    {
        int read = 0;
        var items = new List<Item>();
        foreach (var (relPath, expectedContent) in GenerateDocs.Render(ctx.Root))
        {
            read++;
            string path = Path.Combine(ctx.Root, relPath);
            if (!File.Exists(path)
                || NormalizeLineEndings(File.ReadAllText(path, Encoding.UTF8)) != NormalizeLineEndings(expectedContent))
            {
                items.Add(new Item(
                    relPath,
                    $"{relPath} differs from the model. Run: dotnet run --project src/TaskApp -- generate-docs"));
            }
        }
        return new Result(read, items);
    }

    private static Result GatesDeclared(Context ctx)
    {
        var declared = new SortedSet<string>(ctx.Gates.Keys, StringComparer.Ordinal);
        var implemented = new SortedSet<string>(GateTable.Keys, StringComparer.Ordinal);
        var items = new List<Item>();
        foreach (string name in declared)
        {
            if (!implemented.Contains(name))
            {
                items.Add(new Item(name, $"gate '{name}' is declared in model/gates.yaml and no method implements it."));
            }
        }
        foreach (string name in implemented)
        {
            if (!declared.Contains(name))
            {
                items.Add(new Item(name, $"gate '{name}' is implemented and model/gates.yaml does not declare it."));
            }
        }
        foreach (string name in declared)
        {
            var declaration = Model.Map(ctx.Gates.GetValueOrDefault(name));
            string kind = Model.Text(declaration.GetValueOrDefault("kind"));
            if (!Kinds.Contains(kind))
            {
                var sorted = new SortedSet<string>(Kinds, StringComparer.Ordinal);
                items.Add(new Item(name, $"gate '{name}': kind '{kind}' is not one of [{string.Join(", ", sorted)}]."));
            }
            if (kind == "ratchet" && !declaration.ContainsKey("baseline"))
            {
                items.Add(new Item(name, $"gate '{name}': a ratchet names its baseline file."));
            }
            if (kind == "report" && declaration.GetValueOrDefault("ceiling") is not int)
            {
                items.Add(new Item(name, $"gate '{name}': a report with no ceiling can grow with no failure. Give it a ceiling."));
            }
            if (Model.List(declaration.GetValueOrDefault("planted")).Count == 0)
            {
                items.Add(new Item(name, $"gate '{name}': no planted failure. A gate that nobody saw fail is not yet a rule."));
            }
            if (declaration.GetValueOrDefault("reads_at_least") is not int
                || string.IsNullOrEmpty(Model.Text(declaration.GetValueOrDefault("refuses"))))
            {
                items.Add(new Item(name, $"gate '{name}': 'refuses' and 'reads_at_least' are required."));
            }
        }
        var all = new SortedSet<string>(declared, StringComparer.Ordinal);
        all.UnionWith(implemented);
        return new Result(all.Count, items);
    }

    // ------------------------------------------------------------------------
    // The runner
    // ------------------------------------------------------------------------

    private static SortedSet<string> ReadBaseline(string path)
    {
        var lines = new SortedSet<string>(StringComparer.Ordinal);
        if (File.Exists(path))
        {
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string trimmed = line.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith('#'))
                {
                    lines.Add(trimmed);
                }
            }
        }
        return lines;
    }

    private static int Number(object? value, int fallback) => value is int n ? n : fallback;

    public static Report Run(string root)
    {
        string baseDir = string.IsNullOrEmpty(root) ? "." : root;
        var lines = new List<string>();
        var failures = new List<string>();
        Context ctx;
        try
        {
            ctx = Context.Read(baseDir);
        }
        catch (Exception e)
        {
            failures.Add($"[model] The model cannot be read: {e.Message}");
            return new Report(lines, failures);
        }

        foreach (var (name, gate) in GateTable)
        {
            var declaration = Model.Map(ctx.Gates.GetValueOrDefault(name));
            string kind = declaration.ContainsKey("kind") ? Model.Text(declaration.GetValueOrDefault("kind")) : "hard";
            int floor = Number(declaration.GetValueOrDefault("reads_at_least"), 1);
            var found = new List<string>();
            string note = "";
            int read = 0;
            try
            {
                Result result = gate(ctx);
                read = result.Read;
                var items = result.Items;
                if (read < floor)
                {
                    found.Add($"read {read}, and it must read at least {floor}. A gate that reads nothing cannot fail.");
                }
                if (kind == "ratchet")
                {
                    string file = Model.Text(declaration.GetValueOrDefault("baseline"));
                    var baseline = ReadBaseline(Path.Combine(baseDir, file));
                    var failing = new SortedSet<string>(items.Select(i => i.Key), StringComparer.Ordinal);
                    foreach (var item in items)
                    {
                        if (!baseline.Contains(item.Key))
                        {
                            found.Add($"{item.Message} This is new. Correct it.");
                        }
                    }
                    int kept = 0;
                    foreach (string key in baseline)
                    {
                        if (failing.Contains(key))
                        {
                            kept++;
                        }
                        else
                        {
                            found.Add($"'{key}' is in {file} and no longer fails. Delete the line.");
                        }
                    }
                    note = $"{kept} in the baseline";
                }
                else if (kind == "report")
                {
                    int ceiling = Number(declaration.GetValueOrDefault("ceiling"), 0);
                    if (items.Count > ceiling)
                    {
                        foreach (var item in items)
                        {
                            found.Add(item.Message);
                        }
                        found.Add($"count {items.Count} is above the ceiling {ceiling}.");
                    }
                    note = $"count {items.Count}, ceiling {ceiling}";
                }
                else
                {
                    foreach (var item in items)
                    {
                        found.Add(item.Message);
                    }
                }
            }
            catch (Exception e)
            {
                found.Add($"the gate stopped: {e}");
            }
            string status = found.Count == 0 ? "ok  " : "FAIL";
            lines.Add($"{status}  {name,-26} {kind,-8} read {read,-3} {note}".TrimEnd());
            foreach (string message in found)
            {
                failures.Add($"[{name}] {message}");
            }
        }
        return new Report(lines, failures);
    }

    public static int MainCli(string[] args)
    {
        Report report = Run(args.Length > 0 ? args[0] : ".");
        foreach (string line in report.Lines)
        {
            Console.WriteLine(line);
        }
        foreach (string failure in report.Failures)
        {
            Console.WriteLine($"FAIL {failure}");
        }
        Console.WriteLine($"\n{GateTable.Count} gates, {report.Failures.Count} failure(s)");
        return report.Failures.Count == 0 ? 0 : 1;
    }
}
