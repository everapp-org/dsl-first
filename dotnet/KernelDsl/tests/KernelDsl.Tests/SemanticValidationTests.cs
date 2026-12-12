using Everapp.KernelDsl;
using Xunit;

namespace Everapp.KernelDsl.Tests;

/// <summary>
/// Planted-failure test suite for EVERY Kernel DSL §6 well-formedness rule (KDSL010–KDSL031).
/// </summary>
public sealed class SemanticValidationTests
{
    private static void AssertRuleFires(string expectedDiagnosticId, string source)
    {
        CompilationResult result = KernelDslParser.Compile(source, "planted.dsl");
        Assert.False(result.Success, $"Expected diagnostic {expectedDiagnosticId}, but compilation succeeded.");
        Assert.Contains(result.Diagnostics, d => d.Id == expectedDiagnosticId);
    }

    [Fact]
    public void KDSL010_RefusesUndeclaredTransitionState() =>
        AssertRuleFires(DiagnosticIds.UndeclaredState, """
            domain D { level l { model M {
                states { A, B }
                transitions { A -> Ghost on go }
            } } }
            """);

    [Fact]
    public void KDSL011_RefusesUndeclaredElseState() =>
        AssertRuleFires(DiagnosticIds.UndeclaredElseState, """
            domain D { level l { model M {
                states { A, B }
                transitions { A -> B on go if ok else Missing }
            } } }
            """);

    [Fact]
    public void KDSL012_RefusesTransitionFromFinalState() =>
        AssertRuleFires(DiagnosticIds.TransitionFromFinalState, """
            domain D { level l { model M {
                states { A, Done }
                initial A
                final Done
                transitions {
                    A -> Done on finish
                    Done -> A on reopen
                }
            } } }
            """);

    [Fact]
    public void KDSL013_RefusesDuplicateState() =>
        AssertRuleFires(DiagnosticIds.DuplicateState, """
            domain D { level l { model M {
                states { A, B, A }
            } } }
            """);

    [Fact]
    public void KDSL014_RefusesDuplicateInitial() =>
        AssertRuleFires(DiagnosticIds.DuplicateInitial, """
            domain D { level l { model M {
                states { A, B }
                initial A
                initial B
                transitions { A -> B on go }
            } } }
            """);

    [Fact]
    public void KDSL015_RefusesDuplicateFinal() =>
        AssertRuleFires(DiagnosticIds.DuplicateFinal, """
            domain D { level l { model M {
                states { A, B, C }
                final B
                final C
            } } }
            """);

    [Fact]
    public void KDSL016_RefusesUndeclaredInitialOrFinalState()
    {
        AssertRuleFires(DiagnosticIds.UndeclaredInitialOrFinalState, """
            domain D { level l { model M {
                states { A, B }
                initial Missing
            } } }
            """);
        AssertRuleFires(DiagnosticIds.UndeclaredInitialOrFinalState, """
            domain D { level l { model M {
                states { A, B }
                final Missing
            } } }
            """);
    }

    [Fact]
    public void KDSL017_RefusesInitialStateThatIsAlsoFinal() =>
        AssertRuleFires(DiagnosticIds.InitialStateIsFinal, """
            domain D { level l { model M {
                states { A, B }
                initial A
                final A
                transitions { B -> A on go }
            } } }
            """);

    [Fact]
    public void KDSL018_RefusesUnreachableStateOnlyWhenInitialIsExplicitlyDeclared()
    {
        AssertRuleFires(DiagnosticIds.UnreachableState, """
            domain D { level l { model M {
                states { A, B, Island }
                initial A
                transitions { A -> B on go }
            } } }
            """);

        // Per KERNEL_DSL.md §7.2: a model with no explicit `initial` does NOT get the reachability rule.
        CompilationResult withoutExplicitInitial = KernelDslParser.Compile("""
            domain D { level l { model M {
                states { A, B, Island }
                transitions { A -> B on go }
            } } }
            """);
        Assert.True(withoutExplicitInitial.Success);
    }

    [Fact]
    public void KDSL019_RefusesWildcardSourceWithoutStates() =>
        AssertRuleFires(DiagnosticIds.WildcardWithoutStates, """
            domain D { level l { model M {
                transitions { * -> Reset on reset }
            } } }
            """);

    [Fact]
    public void KDSL020_RefusesPartialStateValues() =>
        AssertRuleFires(DiagnosticIds.PartialStateValues, """
            domain D { level l { model M {
                states { A = "a", B }
            } } }
            """);

    [Fact]
    public void KDSL021_RefusesDuplicateStateWireValue() =>
        AssertRuleFires(DiagnosticIds.DuplicateStateValue, """
            domain D { level l { model M {
                states { A = "same", B = "same" }
            } } }
            """);

    [Fact]
    public void KDSL022_RefusesMultipleNoneStates() =>
        AssertRuleFires(DiagnosticIds.MultipleNoneStates, """
            domain D { level l { model M {
                fields { st: St? }
                states in st { A = none, B = none }
            } } }
            """);

    [Fact]
    public void KDSL023_RefusesUndeclaredStatesInField() =>
        AssertRuleFires(DiagnosticIds.UndeclaredStateField, """
            domain D { level l { model M {
                fields { id: Id }
                states in missing_field { A, B }
            } } }
            """);

    [Fact]
    public void KDSL024_RefusesNoneWithNonOptionalStateField() =>
        AssertRuleFires(DiagnosticIds.NoneRequiresOptionalStateField, """
            domain D { level l { model M {
                fields { status: Status }
                states in status { Unset = none, Active = "active" }
            } } }
            """);

    [Fact]
    public void KDSL025_RefusesNotBuiltOperationWithoutReason() =>
        AssertRuleFires(DiagnosticIds.NotBuiltMissingReason, """
            domain D { level l { service S {
                operation archive status not-built
            } } }
            """);

    [Fact]
    public void KDSL026_RefusesBuiltOperationWithReason() =>
        AssertRuleFires(DiagnosticIds.BuiltOperationHasReason, """
            domain D { level l { service S {
                operation create status ready reason "Should not be here"
            } } }
            """);

    [Fact]
    public void KDSL027_RefusesDuplicateWiringName() =>
        AssertRuleFires(DiagnosticIds.DuplicateWiringName, """
            domain D {
                level l {
                    service S {
                        operation list returns many (id: Int)
                        operation close(id: Int)
                    }
                }
                wiring w { from S.list.id to S.close.id }
                wiring w { from S.list.id to S.close.id }
            }
            """);

    [Fact]
    public void KDSL028_RefusesUnresolvedWiringEndpoint() =>
        AssertRuleFires(DiagnosticIds.UnresolvedWiringEndpoint, """
            domain D {
                level l {
                    service S {
                        operation list returns many (id: Int)
                    }
                }
                wiring w { from S.list.id to S.missingOp.id }
            }
            """);

    [Fact]
    public void KDSL028_RefusesAmbiguousDuplicateOperationInSameService()
    {
        CompilationResult result = KernelDslParser.Compile("""
            domain D {
              level l {
                service S {
                  operation list returns (id: Int)
                  operation list returns (id: Int)
                  operation use(id: Int)
                }
              }
              wiring w {
                from S.list.id
                to S.use.id
              }
            }
            """, "dupop.dsl");
        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, d => d.Id == DiagnosticIds.UnresolvedWiringEndpoint && d.Message.Contains("ambiguous", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void KDSL028_RefusesAmbiguousDuplicateServiceAcrossLevels()
    {
        CompilationResult result = KernelDslParser.Compile("""
            domain D {
              level a {
                service S {
                  operation list returns (id: Int)
                }
              }
              level b {
                service S {
                  operation list returns (id: Int)
                  operation use(id: Int)
                }
              }
              wiring w {
                from S.list.id
                to S.use.id
              }
            }
            """, "dupsvc.dsl");
        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, d => d.Id == DiagnosticIds.UnresolvedWiringEndpoint && d.Message.Contains("ambiguous", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void KDSL029_RefusesDuplicateWiringFieldOrParameter() =>
        AssertRuleFires(DiagnosticIds.MissingWiringField, """
            domain D {
              level l {
                service S {
                  operation list returns (id: Int, id: Int)
                  operation use(id: Int)
                }
              }
              wiring w {
                from S.list.id
                to S.use.id
              }
            }
            """);

    [Fact]
    public void KDSL029_RefusesMissingWiringReturnFieldOrParameter() =>
        AssertRuleFires(DiagnosticIds.MissingWiringField, """
            domain D {
                level l {
                    service S {
                        operation list returns many (other_id: Int)
                        operation close(id: Int)
                    }
                }
                wiring w { from S.list.id to S.close.id }
            }
            """);

    [Fact]
    public void KDSL030_RefusesWiringTypeMismatch() =>
        AssertRuleFires(DiagnosticIds.WiringTypeMismatch, """
            domain D {
                level l {
                    service S {
                        operation list returns many (id: String)
                        operation close(id: Int)
                    }
                }
                wiring w { from S.list.id to S.close.id }
            }
            """);

    [Fact]
    public void KDSL031_RefusesDuplicateNamedTransitions() =>
        AssertRuleFires(DiagnosticIds.DuplicateTransition, """
            domain D {
                level l {
                    model M {
                        states { a, b }
                        initial a
                        transitions {
                            a -> b on go if first
                            a -> b on go if second
                        }
                    }
                }
            }
            """);

    [Fact]
    public void KDSL031_RefusesDuplicateWildcardTransitions() =>
        AssertRuleFires(DiagnosticIds.DuplicateTransition, """
            domain D {
                level l {
                    model M {
                        states { a, b, c }
                        initial a
                        transitions {
                            * -> c on reset if first
                            * -> c on reset if second
                        }
                    }
                }
            }
            """);
}
