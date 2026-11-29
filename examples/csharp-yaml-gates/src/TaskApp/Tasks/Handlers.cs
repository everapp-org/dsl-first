namespace Everapp.TaskApp.Tasks;

/// <summary>
/// Hand-written bodies of the task commands. The model decides that they exist,
/// what they receive and what they may emit. This file decides what they do.
/// </summary>
public static class Handlers
{
    internal static List<Dictionary<string, object?>> GetTasks(IDictionary<string, object?> state)
    {
        if (!state.TryGetValue("tasks", out object? existing) || existing is not List<Dictionary<string, object?>> list)
        {
            list = [];
            state["tasks"] = list;
        }
        return list;
    }

    public static object Create(IDictionary<string, object?> state, IDictionary<string, object?> payload, Bus.Emit emit)
    {
        var tasks = GetTasks(state);
        int id = tasks.Count + 1;
        object? title = payload["title"];
        var task = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["task_id"] = id,
            ["title"] = title,
            ["done"] = false
        };
        tasks.Add(task);
        emit("task.created", new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["task_id"] = id,
            ["title"] = title
        });
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["task_id"] = id
        };
    }

    public static object Complete(IDictionary<string, object?> state, IDictionary<string, object?> payload, Bus.Emit emit)
    {
        object? targetId = payload["task_id"];
        foreach (var task in GetTasks(state))
        {
            if (Equals(task["task_id"], targetId))
            {
                task["done"] = true;
                emit("task.completed", new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["task_id"] = targetId
                });
                return new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["task_id"] = targetId,
                    ["done"] = true
                };
            }
        }
        throw new KeyNotFoundException($"no task {targetId}");
    }

    public static void CountCompleted(IDictionary<string, object?> state, string eventName, IDictionary<string, object?> payload)
    {
        int prev = state.TryGetValue("completed_count", out object? val) && val is int count ? count : 0;
        state["completed_count"] = prev + 1;
    }
}
