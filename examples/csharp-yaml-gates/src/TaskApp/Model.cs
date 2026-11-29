using System.Text;
using YamlDotNet.RepresentationModel;

namespace Everapp.TaskApp;

/// <summary>
/// Read the model. Every other class gets the model from here.
///
/// The model is plain data in YAML files. There is no grammar and no parser of
/// our own. The readers below never throw on a missing key: a model with a
/// defect must reach the gate that names the defect.
/// </summary>
public sealed class Model
{
    public static readonly IReadOnlyList<string> Levels = ["commands", "queries", "subscribers", "middleware"];
    public static readonly IReadOnlySet<string> Built = new HashSet<string>(StringComparer.Ordinal) { "ready", "in-progress" };
    public static readonly IReadOnlySet<string> Statuses = new HashSet<string>(StringComparer.Ordinal) { "ready", "in-progress", "not-built" };

    /// <summary>One declared operation: "context.name", its level, and its declaration.</summary>
    public sealed record Operation(string Name, string Level, IReadOnlyDictionary<string, object?> Declaration)
    {
        public string Context() => Name[..Name.IndexOf('.')];

        public string Status() => Text(Declaration.GetValueOrDefault("status"));
    }

    public IReadOnlyDictionary<string, object?> App { get; }
    public SortedDictionary<string, IReadOnlyDictionary<string, object?>> Contexts { get; } = new(StringComparer.Ordinal);

    private Model(IReadOnlyDictionary<string, object?> app)
    {
        App = app;
    }

    public static IReadOnlyDictionary<string, object?> ReadYaml(string path)
    {
        using var reader = new StreamReader(path, Encoding.UTF8);
        var stream = new YamlStream();
        stream.Load(reader);
        return stream.Documents.Count == 0 ? new Dictionary<string, object?>() : Map(ToObject(stream.Documents[0].RootNode));
    }

    private static object? ToObject(YamlNode? node) => node switch
    {
        YamlScalarNode scalar => ParseScalar(scalar),
        YamlSequenceNode seq => seq.Children.Select(ToObject).ToList(),
        YamlMappingNode map => map.Children.ToDictionary(
            kv => Text(ToObject(kv.Key)),
            kv => ToObject(kv.Value),
            StringComparer.Ordinal),
        _ => null
    };

    private static object? ParseScalar(YamlScalarNode scalar)
    {
        string value = scalar.Value ?? "";
        if (scalar.Style is YamlDotNet.Core.ScalarStyle.SingleQuoted or YamlDotNet.Core.ScalarStyle.DoubleQuoted)
        {
            return value;
        }
        if (int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int number))
        {
            return number;
        }
        if (value == "true") return true;
        if (value == "false") return false;
        return value;
    }

    public static Model Load(string root)
    {
        string baseDir = string.IsNullOrEmpty(root) ? "." : root;
        string modelDir = Path.Combine(baseDir, "model");
        var model = new Model(ReadYaml(Path.Combine(modelDir, "app.yaml")));
        string contextsDir = Path.Combine(modelDir, "contexts");
        if (Directory.Exists(contextsDir))
        {
            foreach (string file in Directory.GetFiles(contextsDir, "*.yaml").OrderBy(p => p, StringComparer.Ordinal))
            {
                var context = ReadYaml(file);
                model.Contexts[Text(context.GetValueOrDefault("context"))] = context;
            }
        }
        return model;
    }

    /// <summary>Each declared operation of the given levels, sorted by context, level order, name.</summary>
    public IReadOnlyList<Operation> Operations(IEnumerable<string> levels)
    {
        var found = new List<Operation>();
        foreach (var (contextName, context) in Contexts)
        {
            foreach (string level in levels)
            {
                var sorted = new SortedDictionary<string, object?>(
                    Map(context.GetValueOrDefault(level)).ToDictionary(kv => kv.Key, kv => kv.Value),
                    StringComparer.Ordinal);
                foreach (var (name, declaration) in sorted)
                {
                    found.Add(new Operation($"{contextName}.{name}", level, Map(declaration)));
                }
            }
        }
        return found;
    }

    public IReadOnlyList<Operation> Operations() => Operations(Levels);

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> Events()
    {
        var declared = new SortedDictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.Ordinal);
        foreach (var context in Contexts.Values)
        {
            foreach (var (name, declaration) in Map(context.GetValueOrDefault("events")))
            {
                declared[name] = Map(declaration);
            }
        }
        return declared;
    }

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> Wirings() =>
        List(App.GetValueOrDefault("wirings")).Select(Map).ToList();

    // -- readers that give an empty value for a missing or malformed key -----

    public static IReadOnlyDictionary<string, object?> Map(object? value)
    {
        if (value is IReadOnlyDictionary<string, object?> ro)
        {
            return ro;
        }
        if (value is IDictionary<string, object?> dict)
        {
            return new Dictionary<string, object?>(dict, StringComparer.Ordinal);
        }
        return new Dictionary<string, object?>(StringComparer.Ordinal);
    }

    public static IReadOnlyList<object?> List(object? value) =>
        value is IReadOnlyList<object?> items ? items : [];

    public static IReadOnlyList<string> Strings(object? value) =>
        List(value).Select(Text).ToList();

    public static string Text(object? value) =>
        value switch
        {
            null => "",
            bool b => b ? "true" : "false",
            _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""
        };
}
