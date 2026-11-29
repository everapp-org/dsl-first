using System.Reflection;

namespace Everapp.TaskApp;

/// <summary>
/// The interpreter: it wires an application from its model.
///
/// This is the ONE file that may call RegisterHandler, RegisterSubscriber or
/// RegisterMiddleware. The gate `single-registration-site` refuses such a call
/// in any other file. So a capability can join the application only through
/// the model.
/// </summary>
public static class Interpreter
{
    /// <summary>The parameter types that a handler of each level must have.</summary>
    public static Type[] Shape(string level) =>
        level is "commands" or "queries"
            ? [typeof(IDictionary<string, object?>), typeof(IDictionary<string, object?>), typeof(Bus.Emit)]
            : [typeof(IDictionary<string, object?>), typeof(string), typeof(IDictionary<string, object?>)];

    /// <summary>Human-readable shape names used in gate diagnostics.</summary>
    public static IReadOnlyList<string> ShapeNames(string level) =>
        level is "commands" or "queries"
            ? ["State", "Payload", "Emit"]
            : ["State", "String", "Payload"];

    /// <summary>Turn "Namespace.Class#Method" into the MethodInfo.</summary>
    internal static MethodInfo Resolve(string pointer, string level)
    {
        string[] parts = pointer.Split('#', 2);
        if (parts.Length == 2)
        {
            Type? type = typeof(Interpreter).Assembly.GetType(parts[0]);
            MethodInfo? method = type?.GetMethod(parts[1], BindingFlags.Public | BindingFlags.Static, Shape(level));
            if (method is not null)
            {
                return method;
            }
        }
        throw new InvalidOperationException($"handled_by '{pointer}' does not resolve");
    }

    private static object? Call(MethodInfo method, params object?[] arguments)
    {
        try
        {
            return method.Invoke(null, arguments);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    /// <summary>Commands and queries of the contexts that the application composes.</summary>
    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> Catalogue(Model model)
    {
        var composed = new HashSet<string>(Model.Strings(model.App.GetValueOrDefault("contexts")), StringComparer.Ordinal);
        var result = new SortedDictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.Ordinal);
        foreach (var operation in model.Operations(["commands", "queries"]))
        {
            if (composed.Contains(operation.Context()))
            {
                result[operation.Name] = operation.Declaration;
            }
        }
        return result;
    }

    public static Bus Start(string root)
    {
        Model model = Model.Load(root);
        var bus = new Bus(Catalogue(model), model.Events());
        var composed = new HashSet<string>(Model.Strings(model.App.GetValueOrDefault("contexts")), StringComparer.Ordinal);
        foreach (var operation in model.Operations())
        {
            if (!composed.Contains(operation.Context()))
            {
                continue;
            }
            if (!Model.Built.Contains(operation.Status()))
            {
                continue; // declared, and not wired
            }
            MethodInfo method = Resolve(Model.Text(operation.Declaration.GetValueOrDefault("handled_by")), operation.Level);
            switch (operation.Level)
            {
                case "commands":
                case "queries":
                    bus.RegisterHandler(operation.Name, (state, payload, emit) => Call(method, state, payload, emit));
                    break;
                case "subscribers":
                    bus.RegisterSubscriber(
                        Model.Text(operation.Declaration.GetValueOrDefault("pattern")),
                        (state, eventName, payload) => Call(method, state, eventName, payload));
                    break;
                case "middleware":
                    bus.RegisterMiddleware((state, name, payload) => Call(method, state, name, payload));
                    break;
                default:
                    throw new InvalidOperationException($"unknown level {operation.Level}");
            }
        }
        return bus;
    }
}
