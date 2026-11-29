using Everapp.TaskApp.Tools;
using Xunit;

namespace Everapp.TaskApp.Tests;

/// <summary>
/// Drive the application through the same seam its users use: the bus.
/// </summary>
public sealed class AppTest
{
    private static readonly string Root = FindProjectRoot();

    private static string FindProjectRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir, "model")) && Directory.Exists(Path.Combine(dir, "src")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        return ".";
    }

    // -- the application ------------------------------------------------------

    [Fact]
    public void CreateListComplete()
    {
        Bus bus = Interpreter.Start(Root);
        var created = (IDictionary<string, object?>)bus.Dispatch("tasks.create", new Dictionary<string, object?>
        {
            ["title"] = "write the model"
        })!;
        var rows = (IList<IDictionary<string, object?>>)bus.Dispatch("tasks.list")!;
        Assert.Single(rows);
        Assert.Equal(1, rows[0]["task_id"]);
        Assert.Equal("write the model", rows[0]["title"]);
        Assert.Equal(false, rows[0]["done"]);

        // The declared wiring: the id of a list row is the payload of complete.
        var done = (IDictionary<string, object?>)bus.Dispatch("tasks.complete", new Dictionary<string, object?>
        {
            ["task_id"] = rows[0]["task_id"]
        })!;
        Assert.Equal(created["task_id"], done["task_id"]);
        Assert.Equal(true, done["done"]);
        Assert.Equal(1, bus.State["completed_count"]);
    }

    [Fact]
    public void TheAuditMiddlewareRecordsEachCommand()
    {
        Bus bus = Interpreter.Start(Root);
        bus.Dispatch("tasks.create", new Dictionary<string, object?> { ["title"] = "a" });
        var entries = (IList<IDictionary<string, object?>>)bus.Dispatch("audit.entries")!;
        Assert.Equal(2, entries.Count);
        Assert.Equal("tasks.create", entries[0]["operation"]);
        Assert.Equal("audit.entries", entries[1]["operation"]);
    }

    [Fact]
    public void AnUndeclaredOperationIsRefusedByName()
    {
        Bus bus = Interpreter.Start(Root);
        var refused = Assert.Throws<Bus.Refused>(() =>
            bus.Dispatch("tasks.delete", new Dictionary<string, object?> { ["task_id"] = 1 }));
        Assert.Equal("'tasks.delete' is not a declared operation", refused.Message);
    }

    [Fact]
    public void AWrongPayloadIsRefused()
    {
        Bus bus = Interpreter.Start(Root);
        var refused = Assert.Throws<Bus.Refused>(() =>
            bus.Dispatch("tasks.complete", new Dictionary<string, object?> { ["task_id"] = "1" }));
        Assert.Contains("field 'task_id' must be int, got String", refused.Message);
    }

    [Fact]
    public void ANotBuiltOperationAnswersWithItsReason()
    {
        Bus bus = Interpreter.Start(Root);
        var notBuilt = Assert.Throws<Bus.NotBuilt>(() =>
            bus.Dispatch("tasks.archive", new Dictionary<string, object?> { ["task_id"] = 1 }));
        Assert.Contains("No decision yet", notBuilt.Message);
    }

    // -- conformance ----------------------------------------------------------

    /// <summary>
    /// The model and the running application, compared in BOTH directions.
    /// One side is read from the files. The other is read from the running bus.
    /// </summary>
    [Fact]
    public void TheWiredOperationsEqualTheDeclaredBuiltOnes()
    {
        var declared = Model.Load(Root)
            .Operations(["commands", "queries"])
            .Where(op => Model.Built.Contains(op.Status()))
            .Select(op => op.Name)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(declared, Interpreter.Start(Root).Registered());
    }

    // -- the gates ------------------------------------------------------------

    [Fact]
    public void EveryGateHolds()
    {
        Gates.Report report = Gates.Run(Root);
        Assert.Empty(report.Failures);
        Assert.Equal(10, report.Lines.Count);
    }

    [Fact]
    public void EveryGateFiresOnItsPlantedFailure()
    {
        VerifyGates.Outcome outcome = VerifyGates.Run(Root);
        Assert.True(outcome.Silent == 0, string.Join("\n", outcome.Lines));
        Assert.True(outcome.Total >= 10, "one planted failure or more for each gate");
    }
}
