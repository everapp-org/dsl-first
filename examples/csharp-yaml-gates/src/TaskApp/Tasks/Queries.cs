namespace Everapp.TaskApp.Tasks;

/// <summary>Hand-written bodies of the task queries.</summary>
public static class Queries
{
    public static object ListAll(IDictionary<string, object?> state, IDictionary<string, object?> payload, Bus.Emit emit) =>
        Handlers.GetTasks(state)
            .Select(row => (IDictionary<string, object?>)new Dictionary<string, object?>(row, StringComparer.Ordinal))
            .ToList();
}
