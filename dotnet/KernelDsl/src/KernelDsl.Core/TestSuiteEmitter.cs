using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

#if KERNEL_DSL_EMBEDDED
namespace Everapp.KernelDsl.Embedded;
#else
namespace Everapp.KernelDsl;
#endif

/// <summary>
/// Derives collision-free, fully <c>global::</c>-qualified xUnit or NUnit 4 test suites from one or more
/// Kernel DSL v1.3 documents per <c>KERNEL_DSL.md</c> §5.2 &amp; §5.4:
/// <list type="bullet">
///   <item>Initial state verification</item>
///   <item>One positive behavioral test for EVERY expanded transition (including non-initial source states), checking target state, emitted events, and <c>do</c> actions</item>
///   <item>One negative branch test for EVERY guarded transition (both named predicates and complex expressions), verifying <c>else</c> fallback or refusal</item>
///   <item>One refusal test for EVERY (final state, trigger) pair</item>
///   <item>Wire-value round-trip tests (including <c>none</c> &lt;-&gt; <c>null</c>)</item>
///   <item><c>not-built</c> operation refusal-with-reason tests</item>
/// </list>
/// </summary>
public static class TestSuiteEmitter
{
    public static IReadOnlyList<GeneratedArtifact> Emit(
        KernelDocument document,
        TestFrameworkKind framework = TestFrameworkKind.XUnit,
        EmitOptions? options = null) =>
        Emit(new[] { document }, framework, options);

    public static IReadOnlyList<GeneratedArtifact> Emit(
        IReadOnlyList<KernelDocument> documents,
        TestFrameworkKind framework = TestFrameworkKind.XUnit,
        EmitOptions? options = null)
    {
        var artifacts = new List<GeneratedArtifact>();
        var fileScope = new SymbolScope();
        CompilationNameMap compNames = CompilationNameMap.Build(documents, options);

        for (int docIdx = 0; docIdx < documents.Count; docIdx++)
        {
            KernelDocument document = documents[docIdx];
            for (int domIdx = 0; domIdx < document.Domains.Count; domIdx++)
            {
                DomainDecl domain = document.Domains[domIdx];
                DomainNameMap domainNames = compNames.ForDomain(docIdx, domIdx);
                string codeNs = domainNames.Namespace;
                string testNs = domainNames.TestNamespace;
                string domainFilePrefix = NamingHelpers.StripLeadingAt(domainNames.DomainName);
                var testTypeScope = new SymbolScope();

                foreach (LevelDecl level in domain.Levels)
                {
                    foreach (ModelDecl model in level.Models)
                    {
                        if (model.States is null || model.States.States.IsEmpty)
                        {
                            continue;
                        }
                        ModelNameMap modelNames = domainNames.ForModel(model);
                        artifacts.Add(EmitModelTests(domain, domainFilePrefix, fileScope, testTypeScope, domainNames, model, modelNames, codeNs, testNs, framework, document.FilePath));
                    }

                    foreach (ServiceDecl service in level.Services)
                    {
                        if (service.Operations.Any(o => o.Status == OperationStatus.NotBuilt))
                        {
                            ServiceNameMap svcNames = domainNames.ForService(service);
                            artifacts.Add(EmitServiceTests(domain, domainFilePrefix, fileScope, testTypeScope, service, svcNames, codeNs, testNs, framework, document.FilePath));
                        }
                    }
                }
            }
        }

        return artifacts;
    }

    private static GeneratedArtifact EmitModelTests(
        DomainDecl domain,
        string domainFilePrefix,
        SymbolScope fileScope,
        SymbolScope testTypeScope,
        DomainNameMap domainNames,
        ModelDecl model,
        ModelNameMap modelNames,
        string codeNs,
        string testNs,
        TestFrameworkKind framework,
        string sourcePath)
    {
        string modelName = modelNames.ClassName;
        string modelClean = NamingHelpers.StripLeadingAt(modelName);
        string qualModel = $"global::{codeNs}.{modelName}";
        string qualEnum = $"global::{codeNs}.{modelNames.EnumName}";
        string qualEnumExt = $"global::{codeNs}.{modelNames.EnumExtensionsName}";
        string statePropName = modelNames.StatePropertyName;
        string initialMember = modelNames.StateMembers[model.EffectiveInitialState!];
        EquatableArray<TransitionDecl> expanded = modelNames.ExpandedTransitions;

        string testClassName = testTypeScope.Reserve($"{modelClean}GeneratedTests");
        var methodScope = new SymbolScope(NamingHelpers.InheritedObjectMembers.Concat(new[] { testClassName }));

        string testAttr = framework == TestFrameworkKind.XUnit
            ? "[global::Xunit.Fact]"
            : "[global::NUnit.Framework.Test]";

        var methods = new List<MemberDeclarationSyntax>();

        // 1. Initial state verification
        string initTest = methodScope.Reserve("StartsInInitialState");
        methods.Add(ParseMemberDeclaration(
            $$"""
            {{testAttr}}
            public void {{initTest}}()
            {
                var sut = new {{qualModel}}();
                {{FormatAssertEqual(framework, $"{qualEnum}.{initialMember}", $"sut.{statePropName}")}}
            }
            """)!);

        // 2. Expanded transition count check (xUnit2013-clean)
        string tableTest = methodScope.Reserve("TransitionTableMatchesExpandedModel");
        methods.Add(ParseMemberDeclaration(
            $$"""
            {{testAttr}}
            public void {{tableTest}}()
            {
                {{FormatAssertCount(framework, expanded.Count, $"{qualModel}.TransitionTable")}}
            }
            """)!);

        // 3. Final state refusal tests: per §5.2, one test proving each final state refuses each trigger.
        var finalStates = model.Finals.SelectMany(f => f.States).Select(s => s.Name).Distinct(StringComparer.Ordinal).ToList();
        if (finalStates.Count > 0)
        {
            string finalMetaTest = methodScope.Reserve("FinalStatesHaveNoOutgoingTransitions");
            var sb = new StringBuilder();
            sb.Append($"{testAttr}\npublic void {finalMetaTest}()\n{{\n");
            foreach (string fs in finalStates)
            {
                string fsMember = modelNames.StateMembers[fs];
                sb.Append($"    {FormatAssertTrue(framework, $"{qualEnumExt}.IsFinal({qualEnum}.{fsMember})")}\n");
                sb.Append($"    foreach (var rule in {qualModel}.TransitionTable)\n    {{\n");
                sb.Append($"        {FormatAssertNotEqual(framework, $"{qualEnum}.{fsMember}", "rule.From")}\n");
                sb.Append("    }\n");
            }
            sb.Append("}");
            methods.Add(ParseMemberDeclaration(sb.ToString())!);

            foreach (string fs in finalStates)
            {
                string fsMember = modelNames.StateMembers[fs];
                string fsSuffix = NamingHelpers.StripLeadingAt(fsMember);
                foreach (var trigEntry in modelNames.Triggers)
                {
                    TriggerSignature sig = trigEntry.Value;
                    string trigSuffix = NamingHelpers.StripLeadingAt(sig.MethodName);
                    string call = FormatTriggerCall("sut", sig, $"{qualEnum}.{initialMember}");
                    string refusalName = methodScope.Reserve($"FinalState_{fsSuffix}_Refuses_{trigSuffix}");
                    methods.Add(ParseMemberDeclaration(
                        $$"""
                        {{testAttr}}
                        public void {{refusalName}}()
                        {
                            var sut = new {{qualModel}}({{qualEnum}}.{{fsMember}});
                            {{FormatAssertThrows(framework, "global::System.InvalidOperationException", $"() => {call}")}}
                        }
                        """)!);
                }
            }
        }

        // 4. Wire-value round-trip tests
        bool hasWireValues = model.States!.States.Any(s => s.ValueKind != StateValueKind.Unspecified);
        if (hasWireValues)
        {
            string wireTest = methodScope.Reserve("WireValuesRoundTripCleanly");
            var sb = new StringBuilder();
            sb.Append($"{testAttr}\npublic void {wireTest}()\n{{\n");
            int varIdx = 0;
            foreach (StateDecl s in model.States.States)
            {
                varIdx++;
                string member = modelNames.StateMembers[s.Name];
                string varName = $"parsed_{varIdx}";
                if (s.ValueKind == StateValueKind.None)
                {
                    sb.Append($"    {FormatAssertNull(framework, $"{qualEnumExt}.ToWireValue({qualEnum}.{member})")}\n");
                    sb.Append($"    {FormatAssertTrue(framework, $"{qualEnumExt}.TryParseWireValue(null, out var {varName})")}\n");
                    sb.Append($"    {FormatAssertEqual(framework, $"{qualEnum}.{member}", varName)}\n");
                }
                else if (s.ValueKind == StateValueKind.Literal && s.LiteralValue is not null)
                {
                    string lit = NamingHelpers.EscapeStringLiteral(s.LiteralValue);
                    sb.Append($"    {FormatAssertEqual(framework, lit, $"{qualEnumExt}.ToWireValue({qualEnum}.{member})")}\n");
                    sb.Append($"    {FormatAssertTrue(framework, $"{qualEnumExt}.TryParseWireValue({lit}, out var {varName})")}\n");
                    sb.Append($"    {FormatAssertEqual(framework, $"{qualEnum}.{member}", varName)}\n");
                }
            }
            sb.Append("}");
            methods.Add(ParseMemberDeclaration(sb.ToString())!);
        }

        // 5. Full §5.2 transition coverage: ONE positive test for EVERY expanded transition
        //    (both initial and non-initial source states), plus ONE negative branch test for EVERY guarded transition.
        int idx = 0;
        foreach (TransitionDecl t in expanded)
        {
            idx++;
            TriggerSignature sig = modelNames.Triggers[t.Trigger];
            string methodName = sig.MethodName;
            string methodSuffix = NamingHelpers.StripLeadingAt(methodName);
            string srcMember = modelNames.StateMembers[t.Source];
            string srcSuffix = NamingHelpers.StripLeadingAt(srcMember);
            string targetMember = modelNames.StateMembers[t.Target];
            string targetSuffix = NamingHelpers.StripLeadingAt(targetMember);
            string call = FormatTriggerCall("sut", sig, $"{qualEnum}.{targetMember}");

            // Count repeated actions per distinct action name so `do x, x` attaches one handler and asserts 2 invocations.
            var actionExpectedCounts = new List<(string ActionName, int ExpectedCount)>();
            var actionIndexByName = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (NameRef act in t.Actions)
            {
                if (actionIndexByName.TryGetValue(act.Name, out int existingIdx))
                {
                    var cur = actionExpectedCounts[existingIdx];
                    actionExpectedCounts[existingIdx] = (cur.ActionName, cur.ExpectedCount + 1);
                }
                else
                {
                    actionIndexByName[act.Name] = actionExpectedCounts.Count;
                    actionExpectedCounts.Add((act.Name, 1));
                }
            }

            string posName = methodScope.Reserve($"Transition_{idx}_{srcSuffix}_To_{targetSuffix}_On_{methodSuffix}_Succeeds");
            var posSb = new StringBuilder();
            posSb.Append($"{testAttr}\npublic void {posName}()\n{{\n");
            posSb.Append($"    var sut = new {qualModel}({qualEnum}.{srcMember});\n");
            if (!string.IsNullOrWhiteSpace(t.Condition))
            {
                GuardSymbolNames g = modelNames.Guards[t.Condition!.Trim()];
                posSb.Append($"    sut.{g.PropertyName} = () => true;\n");
            }
            for (int aIdx = 0; aIdx < actionExpectedCounts.Count; aIdx++)
            {
                ActionSymbolNames a = modelNames.Actions[actionExpectedCounts[aIdx].ActionName];
                posSb.Append($"    int actionCount_{aIdx} = 0;\n");
                posSb.Append($"    sut.{a.PropertyName} = () => actionCount_{aIdx}++;\n");
            }
            posSb.Append($"    var next = {call};\n");
            posSb.Append($"    {FormatAssertEqual(framework, $"{qualEnum}.{targetMember}", "next")}\n");
            posSb.Append($"    {FormatAssertEqual(framework, $"{qualEnum}.{targetMember}", $"sut.{statePropName}")}\n");
            if (!t.Emits.IsEmpty)
            {
                posSb.Append($"    {FormatAssertCount(framework, t.Emits.Count, "sut.EmittedEvents")}\n");
                for (int eIdx = 0; eIdx < t.Emits.Count; eIdx++)
                {
                    string qualEvent = $"global::{codeNs}.{domainNames.EventNames[t.Emits[eIdx].Name]}";
                    posSb.Append($"    {FormatAssertTrue(framework, $"sut.EmittedEvents[{eIdx}] is {qualEvent}")}\n");
                }
            }
            for (int aIdx = 0; aIdx < actionExpectedCounts.Count; aIdx++)
            {
                posSb.Append($"    {FormatAssertEqual(framework, actionExpectedCounts[aIdx].ExpectedCount.ToString(), $"actionCount_{aIdx}")}\n");
            }
            posSb.Append("}");
            methods.Add(ParseMemberDeclaration(posSb.ToString())!);

            if (!string.IsNullOrWhiteSpace(t.Condition))
            {
                GuardSymbolNames g = modelNames.Guards[t.Condition!.Trim()];
                string negName = methodScope.Reserve($"Transition_{idx}_{srcSuffix}_On_{methodSuffix}_WhenGuardFalse");
                var negSb = new StringBuilder();
                negSb.Append($"{testAttr}\npublic void {negName}()\n{{\n");
                negSb.Append($"    var sut = new {qualModel}({qualEnum}.{srcMember});\n");
                negSb.Append($"    sut.{g.PropertyName} = () => false;\n");
                if (t.ElseTarget is not null)
                {
                    string elseMember = modelNames.StateMembers[t.ElseTarget];
                    negSb.Append($"    var next = {call};\n");
                    negSb.Append($"    {FormatAssertEqual(framework, $"{qualEnum}.{elseMember}", "next")}\n");
                    negSb.Append($"    {FormatAssertCount(framework, 0, "sut.EmittedEvents")}\n");
                }
                else
                {
                    negSb.Append($"    {FormatAssertThrows(framework, "global::System.InvalidOperationException", $"() => {call}")}\n");
                }
                negSb.Append("}");
                methods.Add(ParseMemberDeclaration(negSb.ToString())!);
            }
        }

        var testClass = ClassDeclaration(testClassName)
            .AddModifiers(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.SealedKeyword))
            .AddMembers(methods.ToArray());

        if (framework == TestFrameworkKind.NUnit)
        {
            testClass = testClass.AddAttributeLists(
                AttributeList(SingletonSeparatedList(Attribute(ParseName("global::NUnit.Framework.TestFixture")))));
        }

        string content = CSharpCodeEmitter.FormatCompilationUnit(
            testNs,
            Array.Empty<string>(),
            new MemberDeclarationSyntax[] { testClass },
            $"// <auto-generated/> {framework} tests derived from {sourcePath} (domain {domain.Name}, model {model.Name}) — do not edit.");

        string fileName = fileScope.ReserveFileName($"{domainFilePrefix}.{modelClean}.Tests", ".g.cs");
        return new GeneratedArtifact(fileName, content);
    }

    private static GeneratedArtifact EmitServiceTests(
        DomainDecl domain,
        string domainFilePrefix,
        SymbolScope fileScope,
        SymbolScope testTypeScope,
        ServiceDecl service,
        ServiceNameMap svcNames,
        string codeNs,
        string testNs,
        TestFrameworkKind framework,
        string sourcePath)
    {
        string testClassName = testTypeScope.Reserve($"{svcNames.ServiceStem}CatalogGeneratedTests");
        var methodScope = new SymbolScope(NamingHelpers.InheritedObjectMembers.Concat(new[] { testClassName }));
        string testAttr = framework == TestFrameworkKind.XUnit
            ? "[global::Xunit.Fact]"
            : "[global::NUnit.Framework.Test]";
        string qualCatalog = $"global::{codeNs}.{svcNames.CatalogClassName}";
        string qualExType = $"global::{codeNs}.{svcNames.NotBuiltExceptionName}";

        var methods = new List<MemberDeclarationSyntax>();
        var emittedOpNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (OperationDecl op in service.Operations)
        {
            if (op.Status != OperationStatus.NotBuilt || !emittedOpNames.Add(op.Name))
            {
                continue;
            }
            string opSuffix = svcNames.OperationSuffixes[op.Name];
            string opLit = NamingHelpers.EscapeStringLiteral(op.Name);
            string reasonLit = NamingHelpers.EscapeStringLiteral(op.Reason ?? "");
            string testName = methodScope.Reserve($"NotBuiltOperation_{opSuffix}_IsRefusedWithItsReason");
            string assertBlock = framework == TestFrameworkKind.XUnit
                ? $"var ex = global::Xunit.Assert.Throws<{qualExType}>(() => {qualCatalog}.EnsureBuilt({opLit}));\nglobal::Xunit.Assert.Contains({reasonLit}, ex.Reason);"
                : $"var ex = global::NUnit.Framework.Assert.Throws<{qualExType}>(() => {qualCatalog}.EnsureBuilt({opLit}));\nglobal::NUnit.Framework.Assert.That(ex!.Reason, global::NUnit.Framework.Does.Contain({reasonLit}));";

            methods.Add(ParseMemberDeclaration(
                $$"""
                {{testAttr}}
                public void {{testName}}()
                {
                    {{assertBlock}}
                }
                """)!);
        }

        var testClass = ClassDeclaration(testClassName)
            .AddModifiers(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.SealedKeyword))
            .AddMembers(methods.ToArray());

        if (framework == TestFrameworkKind.NUnit)
        {
            testClass = testClass.AddAttributeLists(
                AttributeList(SingletonSeparatedList(Attribute(ParseName("global::NUnit.Framework.TestFixture")))));
        }

        string content = CSharpCodeEmitter.FormatCompilationUnit(
            testNs,
            Array.Empty<string>(),
            new MemberDeclarationSyntax[] { testClass },
            $"// <auto-generated/> {framework} not-built operation tests derived from {sourcePath} — do not edit.");

        string fileName = fileScope.ReserveFileName($"{domainFilePrefix}.{svcNames.ServiceStem}.Tests", ".g.cs");
        return new GeneratedArtifact(fileName, content);
    }

    private static string FormatAssertEqual(TestFrameworkKind framework, string expected, string actual) =>
        framework == TestFrameworkKind.XUnit
            ? $"global::Xunit.Assert.Equal({expected}, {actual});"
            : $"global::NUnit.Framework.Assert.That({actual}, global::NUnit.Framework.Is.EqualTo({expected}));";

    private static string FormatAssertNotEqual(TestFrameworkKind framework, string notExpected, string actual) =>
        framework == TestFrameworkKind.XUnit
            ? $"global::Xunit.Assert.NotEqual({notExpected}, {actual});"
            : $"global::NUnit.Framework.Assert.That({actual}, global::NUnit.Framework.Is.Not.EqualTo({notExpected}));";

    private static string FormatAssertTrue(TestFrameworkKind framework, string expr) =>
        framework == TestFrameworkKind.XUnit
            ? $"global::Xunit.Assert.True({expr});"
            : $"global::NUnit.Framework.Assert.That({expr}, global::NUnit.Framework.Is.True);";

    private static string FormatAssertNull(TestFrameworkKind framework, string expr) =>
        framework == TestFrameworkKind.XUnit
            ? $"global::Xunit.Assert.Null({expr});"
            : $"global::NUnit.Framework.Assert.That({expr}, global::NUnit.Framework.Is.Null);";

    private static string FormatAssertCount(TestFrameworkKind framework, int expectedCount, string collectionExpr)
    {
        if (framework == TestFrameworkKind.XUnit)
        {
            return expectedCount switch
            {
                0 => $"global::Xunit.Assert.Empty({collectionExpr});",
                1 => $"global::Xunit.Assert.Single({collectionExpr});",
                _ => $"global::Xunit.Assert.Equal({expectedCount}, {collectionExpr}.Count);"
            };
        }
        return expectedCount switch
        {
            0 => $"global::NUnit.Framework.Assert.That({collectionExpr}, global::NUnit.Framework.Is.Empty);",
            _ => $"global::NUnit.Framework.Assert.That({collectionExpr}, global::NUnit.Framework.Has.Count.EqualTo({expectedCount}));"
        };
    }

    private static string FormatTriggerCall(string receiver, TriggerSignature sig, string qualTarget)
    {
        var args = new List<string>();
        if (sig.IsMultiTarget)
        {
            args.Add(qualTarget);
        }
        foreach (TriggerParameter param in sig.Parameters)
        {
            if (param.IsRequired)
            {
                args.Add("null");
            }
        }
        return $"{receiver}.{sig.MethodName}({string.Join(", ", args)})";
    }

    private static string FormatAssertThrows(TestFrameworkKind framework, string exType, string action) =>
        framework == TestFrameworkKind.XUnit
            ? $"global::Xunit.Assert.Throws<{exType}>({action});"
            : $"global::NUnit.Framework.Assert.Throws<{exType}>({action});";
}
