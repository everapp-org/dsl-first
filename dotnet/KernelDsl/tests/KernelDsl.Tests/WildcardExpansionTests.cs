using Everapp.KernelDsl;
using Xunit;

namespace Everapp.KernelDsl.Tests;

public sealed class WildcardExpansionTests
{
    [Fact]
    public void InvoiceWildcardExpandsOnlyNonFinalStatesInDeclarationOrder()
    {
        string path = Path.Combine(GrammarParityTests.FindRepoRoot(), "examples", "kernel-dsl-v1.3", "invoice.dsl");
        CompilationResult compiled = KernelDslParser.Compile(File.ReadAllText(path), path);
        Assert.True(compiled.Success);

        ModelDecl invoice = compiled.Document!.Domains[0].Levels[0].Models[0];
        var expanded = KernelDslExpander.ExpandTransitions(invoice);

        Assert.Equal(4, expanded.Count);
        Assert.Equal(("Draft", "Sent", "send"), (expanded[0].Source, expanded[0].Target, expanded[0].Trigger));
        Assert.Equal(("Sent", "Paid", "receivePayment"), (expanded[1].Source, expanded[1].Target, expanded[1].Trigger));
        Assert.Equal(("Draft", "Void", "cancel"), (expanded[2].Source, expanded[2].Target, expanded[2].Trigger));
        Assert.Equal(("Sent", "Void", "cancel"), (expanded[3].Source, expanded[3].Target, expanded[3].Trigger));
    }

    [Fact]
    public void DeviceExplicitRowReplacesWildcardRowInPlaceRegardlessOfOrder()
    {
        string path = Path.Combine(GrammarParityTests.FindRepoRoot(), "examples", "kernel-dsl-v1.3", "device.dsl");
        CompilationResult compiled = KernelDslParser.Compile(File.ReadAllText(path), path);
        Assert.True(compiled.Success);

        ModelDecl door = compiled.Document!.Domains[0].Levels[0].Models[0];
        var expanded = KernelDslExpander.ExpandTransitions(door);

        var resetRows = expanded.Where(t => t.Trigger == "reset").ToList();
        Assert.Equal(4, resetRows.Count);
        Assert.Equal(new[] { "Unknown", "Locked", "Unlocked", "ForcedOpen" }, resetRows.Select(r => r.Source).ToArray());
        Assert.Null(resetRows[0].Condition);
        Assert.Null(resetRows[1].Condition);
        Assert.Null(resetRows[2].Condition);
        Assert.Equal("alarm_is_acknowledged", resetRows[3].Condition);

        // Also verify override declared BEFORE `*` gives the exact same result without duplicating the row.
        CompilationResult beforeStar = KernelDslParser.Compile("""
            domain D { level l { model M {
                states { A, B }
                initial A
                transitions {
                    B -> A on reset if explicit_guard
                    * -> A on reset
                    A -> B on go
                }
            } } }
            """);
        Assert.True(beforeStar.Success);
        var exp2 = KernelDslExpander.ExpandTransitions(beforeStar.Document!.Domains[0].Levels[0].Models[0]);
        var resets2 = exp2.Where(t => t.Trigger == "reset").ToList();
        Assert.Equal(2, resets2.Count);
        Assert.Equal("A", resets2[0].Source);
        Assert.Null(resets2[0].Condition);
        Assert.Equal("B", resets2[1].Source);
        Assert.Equal("explicit_guard", resets2[1].Condition);
    }

    [Fact]
    public void Ikc4TotExpandsToExactNinetyNineTransitionRows()
    {
        string path = Path.Combine(GrammarParityTests.FindRepoRoot(), "examples", "kernel-dsl-v1.3", "ikc4_tot.dsl");
        CompilationResult compiled = KernelDslParser.Compile(File.ReadAllText(path), path);
        Assert.True(compiled.Success);

        var models = compiled.Document!.Domains[0].Levels[0].Models;
        Assert.Equal(2, models.Count);

        var totTurnExpanded = KernelDslExpander.ExpandTransitions(models[0]);
        var epicReviewExpanded = KernelDslExpander.ExpandTransitions(models[1]);

        Assert.Equal(90, totTurnExpanded.Count);
        Assert.Equal(9, epicReviewExpanded.Count);
        Assert.Equal(99, totTurnExpanded.Count + epicReviewExpanded.Count);
    }
}
