namespace Everapp.TaskApp.Audit;

/// <summary>Hand-written body of the audit context.</summary>
public static class Middleware
{
    private static List<IDictionary<string, object?>> GetAudit(IDictionary<string, object?> state)
    {
        if (!state.TryGetValue("audit", out object? existing) || existing is not List<IDictionary<string, object?>> list)
        {
            list = [];
            state["audit"] = list;
        }
        return list;
    }

    public static void Record(IDictionary<string, object?> state, string operation, IDictionary<string, object?> payload) =>
        GetAudit(state).Add(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["operation"] = operation
        });

    public static object Entries(IDictionary<string, object?> state, IDictionary<string, object?> payload, Bus.Emit emit) =>
        GetAudit(state).ToList();
}
