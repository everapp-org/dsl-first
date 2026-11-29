using System.Text;

namespace Everapp.TaskApp.Tools;

/// <summary>
/// Derive the documentation from the model.
///
///     dotnet run --project src/TaskApp -- generate-docs      # write docs/generated/
///
/// The files in docs/generated/ are never edited by hand. The gate `docs-fresh`
/// derives them again and fails the build when a committed file differs.
/// </summary>
public static class GenerateDocs
{
    internal const string Header = "<!-- GENERATED from model/ by src/TaskApp/Tools/GenerateDocs.cs. Do not edit. -->\n\n";

    private static string Or(object? value, string fallback)
    {
        string text = Model.Text(value);
        return string.IsNullOrEmpty(text) ? fallback : text;
    }

    private static string Shape(object? fields)
    {
        var declared = Model.Map(fields);
        if (declared.Count == 0)
        {
            return "nothing";
        }
        return string.Join(", ", declared.Select(kv => $"`{kv.Key}`: {Model.Text(kv.Value)}"));
    }

    internal static string Reference(Model model)
    {
        var sb = new StringBuilder(Header);
        sb.Append("# ").Append(Model.Text(model.App.GetValueOrDefault("application"))).Append(" — reference\n\n");
        sb.Append(Model.Text(model.App.GetValueOrDefault("description"))).Append('\n');
        foreach (string contextName in Model.Strings(model.App.GetValueOrDefault("contexts")))
        {
            var context = model.Contexts.GetValueOrDefault(contextName) ?? new Dictionary<string, object?>();
            sb.Append("\n## Context `").Append(contextName).Append("`\n\n")
                .Append(Model.Text(context.GetValueOrDefault("description"))).Append('\n');
            foreach (string level in new[] { "commands", "queries" })
            {
                string word = level == "commands" ? "command" : "query";
                var sorted = new SortedDictionary<string, object?>(
                    Model.Map(context.GetValueOrDefault(level)).ToDictionary(kv => kv.Key, kv => kv.Value),
                    StringComparer.Ordinal);
                foreach (var (name, value) in sorted)
                {
                    var declaration = Model.Map(value);
                    string status = Model.Text(declaration.GetValueOrDefault("status"));
                    sb.Append("\n### ").Append(word).Append(" `").Append(contextName).Append('.').Append(name).Append("`\n\n");
                    sb.Append(Or(declaration.GetValueOrDefault("description"), "(no description)")).Append("\n\n");
                    sb.Append("- status: **").Append(status).Append("**\n");
                    if (status == "not-built")
                    {
                        sb.Append("- reason: ").Append(Or(declaration.GetValueOrDefault("reason"), "(no reason)")).Append('\n');
                    }
                    sb.Append("- receives: ").Append(Shape(declaration.GetValueOrDefault("payload"))).Append('\n');
                    if (declaration.ContainsKey("result"))
                    {
                        sb.Append("- returns: ").Append(Shape(declaration.GetValueOrDefault("result"))).Append('\n');
                    }
                    if (declaration.ContainsKey("result_item"))
                    {
                        sb.Append("- returns a list, each row: ").Append(Shape(declaration.GetValueOrDefault("result_item"))).Append('\n');
                    }
                    var emits = Model.Strings(declaration.GetValueOrDefault("emits"));
                    if (emits.Count > 0)
                    {
                        sb.Append("- emits: ").Append(string.Join(", ", emits.Select(e => $"`{e}`"))).Append('\n');
                    }
                }
            }
            var sortedEvents = new SortedDictionary<string, object?>(
                Model.Map(context.GetValueOrDefault("events")).ToDictionary(kv => kv.Key, kv => kv.Value),
                StringComparer.Ordinal);
            foreach (var (name, value) in sortedEvents)
            {
                var declaration = Model.Map(value);
                sb.Append("\n### event `").Append(name).Append("`\n\n")
                    .Append(Or(declaration.GetValueOrDefault("description"), "(no description)")).Append("\n\n");
                sb.Append("- carries: ").Append(Shape(declaration.GetValueOrDefault("payload"))).Append('\n');
            }
        }
        sb.Append("\n## What is declared and not built\n\n");
        var absent = model.Operations().Where(op => op.Status() == "not-built").ToList();
        foreach (var operation in absent)
        {
            sb.Append("- `").Append(operation.Name).Append("` — ")
                .Append(Or(operation.Declaration.GetValueOrDefault("reason"), "(no reason)")).Append('\n');
        }
        if (absent.Count == 0)
        {
            sb.Append("Nothing.\n");
        }
        sb.Append("\n## Wirings\n\n| wiring | from | field | to | payload field |\n|---|---|---|---|---|\n");
        foreach (var wiring in model.Wirings())
        {
            sb.Append("| ").Append(Model.Text(wiring.GetValueOrDefault("name")))
                .Append(" | `").Append(Model.Text(wiring.GetValueOrDefault("from")))
                .Append("` | `").Append(Model.Text(wiring.GetValueOrDefault("field")))
                .Append("` | `").Append(Model.Text(wiring.GetValueOrDefault("to")))
                .Append("` | `").Append(Model.Text(wiring.GetValueOrDefault("payload_field"))).Append("` |\n");
        }
        return sb.ToString();
    }

    internal static string Glossary(IReadOnlyDictionary<string, object?> language)
    {
        var sb = new StringBuilder(Header);
        sb.Append("# Glossary\n\n| term | kind | definition | do not write |\n|---|---|---|---|\n");
        var sorted = new SortedDictionary<string, object?>(
            Model.Map(language.GetValueOrDefault("terms")).ToDictionary(kv => kv.Key, kv => kv.Value),
            StringComparer.Ordinal);
        foreach (var (term, value) in sorted)
        {
            var entry = Model.Map(value);
            sb.Append("| **").Append(term).Append("** | ").Append(Model.Text(entry.GetValueOrDefault("kind")))
                .Append(" | ").Append(Model.Text(entry.GetValueOrDefault("definition")))
                .Append(" | ").Append(string.Join(", ", Model.Strings(entry.GetValueOrDefault("refuses")))).Append(" |\n");
        }
        return sb.ToString();
    }

    internal static string GatesPage(IReadOnlyDictionary<string, object?> gates)
    {
        var sb = new StringBuilder(Header);
        sb.Append("# What the build refuses\n\n| gate | kind | refuses | limit |\n|---|---|---|---|\n");
        var sorted = new SortedDictionary<string, object?>(
            Model.Map(gates.GetValueOrDefault("gates")).ToDictionary(kv => kv.Key, kv => kv.Value),
            StringComparer.Ordinal);
        foreach (var (name, value) in sorted)
        {
            var gate = Model.Map(value);
            string kind = Model.Text(gate.GetValueOrDefault("kind"));
            string limit = "";
            if (kind == "ratchet")
            {
                limit = $"baseline `{Model.Text(gate.GetValueOrDefault("baseline"))}`, it only shrinks";
            }
            if (kind == "report")
            {
                limit = $"ceiling {Model.Text(gate.GetValueOrDefault("ceiling"))}";
            }
            sb.Append("| `").Append(name).Append("` | ").Append(kind).Append(" | ")
                .Append(Model.Text(gate.GetValueOrDefault("refuses"))).Append(" | ").Append(limit).Append(" |\n");
        }
        return sb.ToString();
    }

    /// <summary>Return {path relative to root: text} for every derived document.</summary>
    public static IReadOnlyDictionary<string, string> Render(string root)
    {
        string baseDir = string.IsNullOrEmpty(root) ? "." : root;
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["docs/generated/reference.md"] = Reference(Model.Load(baseDir)),
            ["docs/generated/glossary.md"] = Glossary(Model.ReadYaml(Path.Combine(baseDir, "model/language.yaml"))),
            ["docs/generated/gates.md"] = GatesPage(Model.ReadYaml(Path.Combine(baseDir, "model/gates.yaml")))
        };
    }

    public static int MainCli(string[] args)
    {
        string root = args.Length > 0 ? args[0] : ".";
        foreach (var (relPath, content) in Render(root))
        {
            string fullPath = Path.Combine(root, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            File.WriteAllText(fullPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            Console.WriteLine($"wrote {relPath}");
        }
        return 0;
    }
}
