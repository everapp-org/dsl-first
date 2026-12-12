using System.Text.RegularExpressions;
using Everapp.KernelDsl;
using Xunit;

namespace Everapp.KernelDsl.Tests;

/// <summary>
/// Full grammar parity suite mirroring <c>tools/check_kernel_grammar.py</c>:
/// - Every non-sketch example in <c>dsl_first_methodology/KERNEL_DSL.md</c>
/// - All real models in <c>examples/kernel-dsl-v1.3/*.dsl</c>
/// - All 7 VALID regression models (v1.1, v1.2, v1.3)
/// - All 20 INVALID planted-failure models (must be refused with KDSL001)
/// - All 4 READS condition/invariant extraction checks
/// - Windows CRLF input resilience
/// </summary>
public sealed class GrammarParityTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    internal static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir, "dsl_first_methodology", "KERNEL_DSL.md"))
                && Directory.Exists(Path.Combine(dir, "examples", "kernel-dsl-v1.3")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new InvalidOperationException("Could not locate repository root containing dsl_first_methodology/KERNEL_DSL.md.");
    }

    [Fact]
    public void EveryExampleInKernelDslSpecificationParses()
    {
        string specPath = Path.Combine(RepoRoot, "dsl_first_methodology", "KERNEL_DSL.md");
        string text = File.ReadAllText(specPath).Replace("\r\n", "\n");
        var matches = Regex.Matches(text, @"```kotlin\n(.*?)```", RegexOptions.Singleline);

        var wrap = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["domain"] = "{0}",
            ["model"] = "domain D {{ level l {{ {0} }} }}",
            ["service"] = "domain D {{ level l {{ {0} }} }}",
            ["transitions"] = "domain D {{ level l {{ model M {{ {0} }} }} }}",
            ["constraints"] = "domain D {{ {0} }}",
            ["wiring"] = "domain D {{ {0} }}"
        };

        int checkedCount = 0;
        for (int i = 0; i < matches.Count; i++)
        {
            string block = matches[i].Groups[1].Value;
            if (block.Contains("...", StringComparison.Ordinal))
            {
                continue;
            }
            string first = block.TrimStart().Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)[0];
            Assert.True(wrap.TryGetValue(first, out string? template), $"Spec example {i + 1} starts with unknown keyword '{first}'.");
            string wrapped = string.Format(template!, block);

            ParseResult parsed = KernelDslParser.Parse(wrapped, $"KERNEL_DSL.md#example-{i + 1}");
            Assert.True(parsed.Success, $"Spec example {i + 1} ({first}) failed to parse: {string.Join("; ", parsed.Diagnostics.Select(d => d.FormatMsBuild()))}");
            checkedCount++;
        }

        Assert.True(checkedCount >= 8, $"Expected at least 8 specification examples, parsed {checkedCount}.");
    }

    [Theory]
    [InlineData("invoice.dsl")]
    [InlineData("device.dsl")]
    [InlineData("ikc4_tot.dsl")]
    public void RealKernelDslV13ExampleFilesCompileCleanly(string fileName)
    {
        string path = Path.Combine(RepoRoot, "examples", "kernel-dsl-v1.3", fileName);
        string source = File.ReadAllText(path);

        CompilationResult result = KernelDslParser.Compile(source, path);
        Assert.True(result.Success, $"{fileName} failed compilation: {string.Join("\n", result.Diagnostics.Select(d => d.FormatMsBuild()))}");
        Assert.Empty(result.Diagnostics);
    }

    [Theory]
    [InlineData("invoice.dsl")]
    [InlineData("device.dsl")]
    [InlineData("ikc4_tot.dsl")]
    public void WindowsCrlfInputProducesByteIdenticalPureLfGeneratedCode(string fileName)
    {
        string path = Path.Combine(RepoRoot, "examples", "kernel-dsl-v1.3", fileName);
        string lfSource = File.ReadAllText(path).Replace("\r\n", "\n");
        string crlfSource = lfSource.Replace("\n", "\r\n");

        CompilationResult lfResult = KernelDslParser.Compile(lfSource, fileName);
        CompilationResult crlfResult = KernelDslParser.Compile(crlfSource, fileName);

        Assert.True(lfResult.Success);
        Assert.True(crlfResult.Success);

        var lfFiles = CSharpCodeEmitter.Emit(lfResult.Document!);
        var crlfFiles = CSharpCodeEmitter.Emit(crlfResult.Document!);

        Assert.Equal(lfFiles.Count, crlfFiles.Count);
        for (int i = 0; i < lfFiles.Count; i++)
        {
            Assert.Equal(lfFiles[i].FileName, crlfFiles[i].FileName);
            Assert.Equal(lfFiles[i].Content, crlfFiles[i].Content);
            Assert.DoesNotContain("\r\n", crlfFiles[i].Content, StringComparison.Ordinal);
        }
    }

    public static IEnumerable<object[]> ValidModels()
    {
        yield return new object[]
        {
            "a v1.1 model, unchanged",
            """
            domain Billing {
                description "Invoices."
                level domain {
                    model Invoice {
                        description "One invoice."
                        fields {
                            id: InvoiceId
                            lines: List<Line, Tax>
                        }
                        states { Sent Paid Error }
                        transitions {
                            Sent -> Paid on receivePayment(amount)
                                if amount > 0
                                emits InvoicePaid, LedgerUpdated
                                do updateLedger
                            Sent -> Error on receivePayment(amount)
                                if amount <= 0
                                else Sent
                        }
                        invariants { total >= 0 }
                    }
                    service Billing {
                        description "Operations."
                        operation send(invoiceId)
                        operation close
                    }
                }
                constraints {
                    forbid imports from package billing.ui.*
                }
            }
            """
        };
        yield return new object[]
        {
            "v1.2: typed parameters, a result, each status, a wiring",
            """
            domain Tasks {
                level application {
                    service TaskService {
                        operation listTasks returns many (task_id: Int, title: String)
                        operation createTask(title: String) returns (task_id: Int) status ready
                        operation completeTask(task_id: Int) returns (task_id: Int, done: Bool)
                            status in-progress
                        operation archiveTask(task_id: Int)
                            status not-built reason "No decision yet."
                        operation mixed(a, b: List<Int>, c: String[])
                    }
                }
                wiring completeFromList {
                    description "The list row gives the id."
                    from TaskService.listTasks.task_id
                    to   TaskService.completeTask.task_id
                }
                wiring second { from A.b.c to D.e.f }
            }
            """
        };
        yield return new object[]
        {
            "single-line // comments throughout a model",
            """
            // Leading file comment
            domain Notes {
                description "Commented model."
                level domain {
                    // Entity comment
                    model Note {
                        fields {
                            id: NoteId // inline field comment
                            title: String
                        }
                        states { Draft, Published }
                        transitions {
                            // Publish transition
                            Draft -> Published on publish
                                emits NotePublished
                        }
                    }
                }
                level application {
                    service NoteService {
                        // Operation comment
                        operation listNotes returns many (note_id: NoteId, title: String)
                        operation publishNote(note_id: NoteId)
                    }
                }
                // Wiring comment
                wiring publishFromList {
                    from NoteService.listNotes.note_id
                    to   NoteService.publishNote.note_id
                }
            }
            """
        };
        yield return new object[]
        {
            "optional ? suffix type shorthand alongside Optional<T>",
            """
            domain Tasks {
                level domain {
                    model Task {
                        fields {
                            id: TaskId
                            parentId: TaskId?
                            assignee: Optional<UserId>
                            labels: List<String?>
                        }
                        states { Open, Done }
                    }
                }
                level application {
                    service TaskService {
                        operation assignTask(task_id: TaskId, parent_id: TaskId?, assignee: Optional<UserId>)
                            returns (task_id: TaskId, parent_id: TaskId?)
                    }
                }
            }
            """
        };
        yield return new object[]
        {
            "a v1.2 model with states named initial, final, in and none",
            """
            domain D {
                level l {
                    model M {
                        states { initial final, in none }
                        transitions {
                            initial -> final on go
                            in -> none on stop
                        }
                    }
                }
            }
            """
        };
        yield return new object[]
        {
            "v1.3: states in, values, none, initial, final, the source *",
            """
            domain Billing {
                level domain {
                    model Invoice {
                        fields {
                            id: InvoiceId
                            state: InvoiceState?
                        }
                        states in state {
                            Unknown = none
                            Draft = "draft", Sent = "sent"
                            Paid = "paid" Void = "void"
                        }
                        initial Draft
                        final Paid, Void
                        transitions {
                            Draft -> Sent on send
                            Sent -> Paid on pay(amount) if payment_covers_total else Sent emits InvoicePaid do notify
                            * -> Void on cancel
                                emits InvoiceVoided
                        }
                        invariants {
                            // A comment line.
                            total >= 0   // a comment after an invariant
                            A paid invoice has no open line.
                        }
                    }
                }
            }
            """
        };
        yield return new object[]
        {
            "v1.3: final with one state, and no initial",
            "domain D { level l { model M { states { A, B } final B transitions { A -> B on go } } } }"
        };
    }

    [Theory]
    [MemberData(nameof(ValidModels))]
    public void EveryValidModelParses(string label, string source)
    {
        ParseResult result = KernelDslParser.Parse(source, label);
        Assert.True(result.Success, $"{label} must parse: {string.Join("; ", result.Diagnostics.Select(d => d.FormatMsBuild()))}");
    }

    public static IEnumerable<object[]> InvalidModels()
    {
        yield return new object[] { "a status outside the closed set", "domain D { level l { service S { operation a status planned } } }" };
        yield return new object[] { "a reason with no status", "domain D { level l { service S { operation a reason \"why\" } } }" };
        yield return new object[] { "a status before returns", "domain D { level l { service S { operation a status ready returns (x: Int) } } }" };
        yield return new object[] { "returns with no fields", "domain D { level l { service S { operation a returns () } } }" };
        yield return new object[] { "a wiring endpoint of two parts", "domain D { wiring w { from S.a to S.b.c } }" };
        yield return new object[] { "a wiring with no `to`", "domain D { wiring w { from S.a.b } }" };
        yield return new object[] { "a wiring inside a level", "domain D { level l { wiring w { from S.a.b to S.c.d } } }" };
        yield return new object[] { "a parameter type with a space", "domain D { level l { service S { operation a(x: Big Int) } } }" };
        yield return new object[] { "v1.3: a hyphen in a state name", "domain D { level l { model M { states { main-line, Open } } } }" };
        yield return new object[] { "v1.3: a wildcard target", "domain D { level l { model M { states { A } transitions { A -> * on go } } } }" };
        yield return new object[] { "v1.3: a state value that is a number", "domain D { level l { model M { states { A = 1 } } } }" };
        yield return new object[] { "v1.3: a state value that is a bare word", "domain D { level l { model M { states { A = open } } } }" };
        yield return new object[] { "v1.3: initial with two states", "domain D { level l { model M { states { A, B } initial A, B } } }" };
        yield return new object[] { "v1.3: final with no state", "domain D { level l { model M { states { A } final } } }" };
        yield return new object[] { "v1.3: states in with no field", "domain D { level l { model M { states in { A } } } }" };
        yield return new object[] { "v1.3: initial in a level", "domain D { level l { initial A } }" };
        yield return new object[] { "v1.3: an empty condition before else", "domain D { level l { model M { states { A, B } transitions { A -> B on go if else A } } } }" };
        yield return new object[] { "v1.3: an empty condition before a comment", "domain D { level l { model M { states { A, B } transitions { A -> B on go if // c\n } } } }" };
        yield return new object[] { "v1.3: an empty condition before emits", "domain D { level l { model M { states { A, B } transitions { A -> B on go if emits E } } } }" };
        yield return new object[] { "v1.3: an empty condition before do", "domain D { level l { model M { states { A, B } transitions { A -> B on go if do y } } } }" };
    }

    [Theory]
    [MemberData(nameof(InvalidModels))]
    public void EveryInvalidModelIsRefused(string label, string source)
    {
        ParseResult result = KernelDslParser.Parse(source, label);
        Assert.False(result.Success, $"{label} must be refused, but parser accepted it.");
        Assert.Contains(result.Diagnostics, d => d.Id == DiagnosticIds.SyntaxError);
    }

    [Fact]
    public void ReadChecksMatchConditionsAndInvariantsExactly()
    {
        var cases = new (string Label, string Source, string[] ExpectedConditions, string[] ExpectedInvariants)[]
        {
            (
                "v1.3: a // comment after a condition is a comment",
                "domain D { level l { model M { states { A, B } transitions {\n    A -> B on go if ready // the host checks this\n} } } }",
                new[] { "ready" },
                Array.Empty<string>()
            ),
            (
                "v1.3: else, emits and do on the line of the condition",
                "domain D { level l { model M { states { A, B } transitions {\n    A -> B on go if ready else A emits Gone do log\n} } } }",
                new[] { "ready" },
                Array.Empty<string>()
            ),
            (
                "v1.3: a condition word that only contains do or else",
                "domain D { level l { model M { states { A, B } transitions {\n    A -> B on go if is_done_or_elsewhere\n} } } }",
                new[] { "is_done_or_elsewhere" },
                Array.Empty<string>()
            ),
            (
                "v1.3: one invariant on each line, comments ignored",
                "domain D { level l { model M { states { A } invariants {\n    // The total is never negative.\n    total >= 0 // an inline comment\n    count <= 10\n} } } }",
                Array.Empty<string>(),
                new[] { "total >= 0", "count <= 10" }
            )
        };

        foreach (var (label, source, expectedConds, expectedInvs) in cases)
        {
            ParseResult parsed = KernelDslParser.Parse(source, label);
            Assert.True(parsed.Success, $"{label} failed to parse.");
            ModelDecl model = parsed.Document!.Domains[0].Levels[0].Models[0];
            string[] gotConds = model.Transitions.Where(t => t.Condition is not null).Select(t => t.Condition!).ToArray();
            string[] gotInvs = model.Invariants.Select(i => i.Text).ToArray();
            Assert.Equal(expectedConds, gotConds);
            Assert.Equal(expectedInvs, gotInvs);
        }
    }
}
