using System.Text;

namespace Everapp.TaskApp.Tools;

/// <summary>
/// Prove that every gate FIRES.
///
///     dotnet run --project src/TaskApp -- verify-gates
///
/// A gate that nobody has watched fail is not yet a rule: it can be green
/// because it looks at nothing. For each planted failure in model/gates.yaml
/// this class copies the project, puts the defect back, runs the gates on the
/// copy, and requires a failure of the SAME gate that holds the expected text.
/// </summary>
public static class VerifyGates
{
    public sealed record Outcome(int Total, int Silent, IReadOnlyList<string> Lines);

    private static void CopyProject(string fromDir, string toDir)
    {
        foreach (string dir in Directory.GetDirectories(fromDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(fromDir, dir);
            string first = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (first is "bin" or "obj" or "TestResults" or ".git")
            {
                continue;
            }
            Directory.CreateDirectory(Path.Combine(toDir, rel));
        }
        foreach (string file in Directory.GetFiles(fromDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(fromDir, file);
            string[] parts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (parts.Any(p => p is "bin" or "obj" or "TestResults" or ".git"))
            {
                continue;
            }
            string dest = Path.Combine(toDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, overwrite: true);
        }
    }

    public static Outcome Run(string root)
    {
        string baseDir = Path.GetFullPath(string.IsNullOrEmpty(root) ? "." : root);
        var lines = new List<string>();
        Gates.Report clean = Gates.Run(baseDir);
        if (clean.Failures.Count > 0)
        {
            foreach (string failure in clean.Failures)
            {
                lines.Add($"FAIL {failure}");
            }
            lines.Add("The clean project must be green before a planted failure means anything.");
            return new Outcome(0, 1, lines);
        }
        var gates = Model.Map(Model.ReadYaml(Path.Combine(baseDir, "model/gates.yaml")).GetValueOrDefault("gates"));
        int total = 0;
        int silent = 0;
        foreach (var (name, gateObj) in new SortedDictionary<string, object?>(
                     gates.ToDictionary(kv => kv.Key, kv => kv.Value),
                     StringComparer.Ordinal))
        {
            foreach (object? planted in Model.List(Model.Map(gateObj).GetValueOrDefault("planted")))
            {
                var defect = Model.Map(planted);
                string file = Model.Text(defect.GetValueOrDefault("file"));
                string find = Model.Text(defect.GetValueOrDefault("find"));
                string expect = Model.Text(defect.GetValueOrDefault("expect"));
                total++;
                string tempDir = Path.Combine(Path.GetTempPath(), $"planted-{Guid.NewGuid():N}");
                try
                {
                    string project = Path.Combine(tempDir, "project");
                    Directory.CreateDirectory(project);
                    CopyProject(baseDir, project);
                    string target = Path.Combine(project, file);
                    string text = File.ReadAllText(target, Encoding.UTF8).Replace("\r\n", "\n");
                    string normalizedFind = find.Replace("\r\n", "\n");
                    string normalizedReplace = Model.Text(defect.GetValueOrDefault("replace")).Replace("\r\n", "\n");
                    int at = text.IndexOf(normalizedFind, StringComparison.Ordinal);
                    if (at < 0)
                    {
                        lines.Add($"BROKEN {name}: the text to replace is not in {file}");
                        silent++;
                        continue;
                    }
                    string replaced = string.Concat(
                        text.AsSpan(0, at),
                        normalizedReplace,
                        text.AsSpan(at + normalizedFind.Length));
                    File.WriteAllText(target, replaced, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                    var failures = Gates.Run(project).Failures;
                    bool fires = failures.Any(f => f.StartsWith($"[{name}]", StringComparison.Ordinal) && f.Contains(expect, StringComparison.Ordinal));
                    if (fires)
                    {
                        string snippet = expect.Length > 60 ? expect[..60] : expect;
                        lines.Add($"fires  {name,-26} {snippet}");
                    }
                    else
                    {
                        silent++;
                        lines.Add($"SILENT {name}: expected a failure with '{expect}', got:");
                        foreach (string failure in failures)
                        {
                            lines.Add($"       {failure}");
                        }
                    }
                }
                finally
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, recursive: true);
                    }
                }
            }
        }
        lines.Add("");
        lines.Add($"{total} planted failures, {total - silent} fire, {silent} do not");
        return new Outcome(total, silent, lines);
    }

    public static int MainCli(string[] args)
    {
        Outcome outcome = Run(args.Length > 0 ? args[0] : ".");
        foreach (string line in outcome.Lines)
        {
            Console.WriteLine(line);
        }
        return outcome.Silent == 0 ? 0 : 1;
    }
}
