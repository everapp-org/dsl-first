namespace Everapp.TaskApp;

/// <summary>
/// The one seam that every command, query and event crosses.
///
/// The bus knows the catalogue, which the interpreter derives from the model.
/// It refuses an operation that the model does not declare, a payload that has
/// the wrong shape, and an event that the operation did not declare.
/// </summary>
public sealed class Bus
{
    private static readonly IReadOnlyDictionary<string, Type> Types = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        ["str"] = typeof(string),
        ["int"] = typeof(int),
        ["bool"] = typeof(bool)
    };

    /// <summary>The bus refused a request. The message names what was refused.</summary>
    public class Refused(string message) : Exception(message);

    /// <summary>The operation is declared as not built. The message gives the reason.</summary>
    public sealed class NotBuilt(string message) : Refused(message);

    public delegate void Emit(string eventName, IDictionary<string, object?> payload);

    public delegate object? Handler(IDictionary<string, object?> state, IDictionary<string, object?> payload, Emit emit);

    public delegate void Subscriber(IDictionary<string, object?> state, string eventName, IDictionary<string, object?> payload);

    public delegate void Middleware(IDictionary<string, object?> state, string operation, IDictionary<string, object?> payload);

    private sealed record Subscription(string Pattern, Subscriber Subscriber);

    private readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> _catalogue;
    private readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> _events;
    private readonly Dictionary<string, Handler> _handlers = new(StringComparer.Ordinal);
    private readonly List<Subscription> _subscribers = [];
    private readonly List<Middleware> _middleware = [];
    public IDictionary<string, object?> State { get; } = new Dictionary<string, object?>(StringComparer.Ordinal);

    public Bus(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> catalogue,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> events)
    {
        _catalogue = catalogue;
        _events = events;
    }

    // -- registration: called by the interpreter and by nothing else ---------

    public void RegisterHandler(string name, Handler handler) => _handlers[name] = handler;

    public void RegisterSubscriber(string pattern, Subscriber subscriber) =>
        _subscribers.Add(new Subscription(pattern, subscriber));

    public void RegisterMiddleware(Middleware function) => _middleware.Add(function);

    public ISet<string> Registered() => new HashSet<string>(_handlers.Keys, StringComparer.Ordinal);

    // -- use ------------------------------------------------------------------

    public object? Dispatch(string name) => Dispatch(name, new Dictionary<string, object?>(StringComparer.Ordinal));

    public object? Dispatch(string name, IDictionary<string, object?> payload)
    {
        if (!_catalogue.TryGetValue(name, out var declaration))
        {
            throw new Refused($"'{name}' is not a declared operation");
        }
        if (Model.Text(declaration.GetValueOrDefault("status")) == "not-built")
        {
            throw new NotBuilt($"'{name}' is not built yet: {Model.Text(declaration.GetValueOrDefault("reason"))}");
        }
        CheckShape($"payload of {name}", Model.Map(declaration.GetValueOrDefault("payload")), payload);
        foreach (var function in _middleware)
        {
            function(State, name, payload);
        }
        var allowed = new HashSet<string>(Model.Strings(declaration.GetValueOrDefault("emits")), StringComparer.Ordinal);
        void EmitEvent(string eventName, IDictionary<string, object?> eventPayload)
        {
            if (!allowed.Contains(eventName))
            {
                throw new Refused($"'{name}' emitted '{eventName}', which it does not declare");
            }
            CheckShape($"payload of {eventName}", Model.Map(_events[eventName].GetValueOrDefault("payload")), eventPayload);
            foreach (var subscription in _subscribers)
            {
                if (subscription.Pattern == eventName)
                {
                    subscription.Subscriber(State, eventName, eventPayload);
                }
            }
        }
        return _handlers[name](State, payload, EmitEvent);
    }

    private static void CheckShape(
        string what,
        IReadOnlyDictionary<string, object?> declared,
        IDictionary<string, object?> value)
    {
        var givenKeys = new SortedSet<string>(value.Keys, StringComparer.Ordinal);
        var declaredKeys = new SortedSet<string>(declared.Keys, StringComparer.Ordinal);
        if (!givenKeys.SetEquals(declaredKeys))
        {
            throw new Refused($"{what}: fields [{string.Join(", ", givenKeys)}] given, [{string.Join(", ", declaredKeys)}] declared");
        }
        foreach (var (field, typeObj) in declared)
        {
            string typeName = Model.Text(typeObj);
            value.TryGetValue(field, out object? item);
            if (!Types.TryGetValue(typeName, out Type? expectedType) || item is null || !expectedType.IsInstanceOfType(item))
            {
                string actualName = item is null ? "null" : item.GetType().Name;
                throw new Refused($"{what}: field '{field}' must be {typeName}, got {actualName}");
            }
        }
    }
}
