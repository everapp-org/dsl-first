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
/// Derives collision-free xUnit or NUnit 4 test suites from Kernel DSL v1.3 models per <c>KERNEL_DSL.md</c> §5.2 &amp; §5.4:
/// <list type="bullet">
///   <item>Initial state verification</item>
///   <item>Expanded transition coverage (after <c>*</c> wildcard expansion)</item>
///   <item>Guard (<c>if</c> / <c>else</c>) branch tests</item>
///   <item>Final-state trigger refusal tests</item>
///   <item>Wire-value round-trip tests (including <c>none</c> &lt;-&gt; <c>null</c>)</item>
///   <item><c>not-built</c> operation refusal-with-reason tests</item>
/// </list>
/// </summary>
public static class TestSuiteEmitter
{
    public static IReadOnlyList<GeneratedArtifact> Emit(
        KernelDocument document,
        TestFrameworkKind framework = TestFrameworkKind.XUnit,
        EmitOptions? options = null)
    {
        var artifacts = new List<GeneratedArtifact>();
        DocumentNameMap docNames = DocumentNameMap.Build(document, options);

        foreach (DomainDecl domain in document.Domains)
        {
            DomainNameMap domainNames = docNames.ForDomain(domain);
            string codeNs = domainNames.Namespace;
            string testNs = $"{codeNs}.Tests";
            string domainFilePrefix = NamingHelpers.StripLeadingAt(domainNames.DomainName);

            foreach (LevelDecl level in domain.Levels)
            {
                foreach (ModelDecl model in level.Models)
                {
                    if (model.States is null || model.States.States.IsEmpty)
                    {
                        continue;
                    }
                    ModelNameMap modelNames = domainNames.ForModel(model);
                    artifacts.Add(EmitModelTests(domain, domainFilePrefix, model, modelNames, codeNs, testNs, framework, document.FilePath));
                }

                foreach (ServiceDecl service in level.Services)
                {
                    if (service.Operations.Any(o => o.Status == OperationStatus.NotBuilt))
                    {
                        ServiceNameMap svcNames = domainNames.ForService(service);
                        artifacts.Add(EmitServiceTests(domain, domainFilePrefix, service, svcNames, codeNs, testNs, framework, document.FilePath));
                    }
                }
            }
        }

        return artifacts;
    }

    private static GeneratedArtifact EmitModelTests(
        DomainDecl domain,
        string domainFilePrefix,
        ModelDecl model,
        ModelNameMap modelNames,
        string codeNs,
        string testNs,
        TestFrameworkKind framework,
        string sourcePath)
    {
        string modelName = modelNames.ClassName;
        string modelClean = NamingHelpers.StripLeadingAt(modelName);
        string enumName = modelNames.EnumName;
        string enumClean = NamingHelpers.StripLeadingAt(enumName);
        string statePropName = modelNames.StatePropertyName;
        string initialMember = modelNames.StateMembers[model.EffectiveInitialState!];
        EquatableArray<TransitionDecl> expanded = modelNames.ExpandedTransitions;

        string testAttr = framework == TestFrameworkKind.XUnit ? "[Fact]" : "[Test]";
        string frameworkUsing = framework == TestFrameworkKind.XUnit ? "Xunit" : "NUnit.Framework";

        var methods = new List<MemberDeclarationSyntax>();

        methods.Add(ParseMemberDeclaration(
            $$"""
            {{testAttr}}
            public void StartsInInitialState()
            {
                var sut = new {{modelName}}();
                {{FormatAssertEqual(framework, $"{enumName}.{initialMember}", $"sut.{statePropName}")}}
            }
            """)!);

        methods.Add(ParseMemberDeclaration(
            $$"""
            {{testAttr}}
            public void TransitionTableMatchesExpandedModel()
            {
                {{FormatAssertEqual(framework, expanded.Count.ToString(), $"{modelName}.TransitionTable.Count")}}
            }
            """)!);

        var finalStates = model.Finals.SelectMany(f => f.States).Select(s => s.Name).Distinct(StringComparer.Ordinal).ToList();
        if (finalStates.Count > 0)
        {
            var sb = new StringBuilder();
            sb.Append($"{testAttr}\npublic void FinalStatesHaveNoOutgoingTransitions()\n{{\n");
            foreach (string fs in finalStates)
            {
                string fsMember = modelNames.StateMembers[fs];
                sb.Append($"    {FormatAssertTrue(framework, $"{enumName}.{fsMember}.IsFinal()")}\n");
                sb.Append($"    foreach (var rule in {modelName}.TransitionTable)\n    {{\n");
                sb.Append($"        {FormatAssertNotEqual(framework, $"{enumName}.{fsMember}", "rule.From")}\n");
                sb.Append("    }\n");
            }
            sb.Append("}");
            methods.Add(ParseMemberDeclaration(sb.ToString())!);
        }

        bool hasWireValues = model.States!.States.Any(s => s.ValueKind != StateValueKind.Unspecified);
        if (hasWireValues)
        {
            var sb = new StringBuilder();
            sb.Append($"{testAttr}\npublic void WireValuesRoundTripCleanly()\n{{\n");
            int varIdx = 0;
            foreach (StateDecl s in model.States.States)
            {
                varIdx++;
                string member = modelNames.StateMembers[s.Name];
                string varName = $"parsed_{varIdx}";
                if (s.ValueKind == StateValueKind.None)
                {
                    sb.Append($"    {FormatAssertNull(framework, $"{enumName}.{member}.ToWireValue()")}\n");
                    sb.Append($"    {FormatAssertTrue(framework, $"{enumClean}Extensions.TryParseWireValue(null, out var {varName})")}\n");
                    sb.Append($"    {FormatAssertEqual(framework, $"{enumName}.{member}", varName)}\n");
                }
                else if (s.ValueKind == StateValueKind.Literal && s.LiteralValue is not null)
                {
                    string lit = NamingHelpers.EscapeStringLiteral(s.LiteralValue);
                    sb.Append($"    {FormatAssertEqual(framework, lit, $"{enumName}.{member}.ToWireValue()")}\n");
                    sb.Append($"    {FormatAssertTrue(framework, $"{enumClean}Extensions.TryParseWireValue({lit}, out var {varName})")}\n");
                    sb.Append($"    {FormatAssertEqual(framework, $"{enumName}.{member}", varName)}\n");
                }
            }
            sb.Append("}");
            methods.Add(ParseMemberDeclaration(sb.ToString())!);
        }

        var triggerGroups = expanded.GroupBy(t => t.Trigger, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        int idx = 0;
        foreach (TransitionDecl t in expanded)
        {
            if (!string.Equals(t.Source, model.EffectiveInitialState, StringComparison.Ordinal))
            {
                continue;
            }
            idx++;
            bool isMultiTarget = CSharpCodeEmitter.IsMultiTargetTrigger(triggerGroups[t.Trigger]);
            string methodName = modelNames.TriggerMethods[t.Trigger];
            string methodSuffix = NamingHelpers.StripLeadingAt(methodName);
            string srcSuffix = NamingHelpers.StripLeadingAt(modelNames.StateMembers[t.Source]);
            string targetMember = modelNames.StateMembers[t.Target];
            string targetSuffix = NamingHelpers.StripLeadingAt(targetMember);
            string call = isMultiTarget ? $"sut.{methodName}({enumName}.{targetMember})" : $"sut.{methodName}()";

            var posSb = new StringBuilder();
            posSb.Append($"{testAttr}\npublic void Transition_{idx}_{srcSuffix}_To_{targetSuffix}_On_{methodSuffix}_Succeeds()\n{{\n");
            posSb.Append($"    var sut = new {modelName}();\n");
            if (NamingHelpers.IsSingleIdentifier(t.Condition))
            {
                string guardSuffix = modelNames.GuardSuffixes[t.Condition!.Trim()];
                posSb.Append($"    sut.Guard{guardSuffix} = () => true;\n");
            }
            posSb.Append($"    var next = {call};\n");
            posSb.Append($"    {FormatAssertEqual(framework, $"{enumName}.{targetMember}", "next")}\n");
            posSb.Append($"    {FormatAssertEqual(framework, $"{enumName}.{targetMember}", $"sut.{statePropName}")}\n");
            posSb.Append("}");
            methods.Add(ParseMemberDeclaration(posSb.ToString())!);

            if (NamingHelpers.IsSingleIdentifier(t.Condition))
            {
                string guardSuffix = modelNames.GuardSuffixes[t.Condition!.Trim()];
                var negSb = new StringBuilder();
                negSb.Append($"{testAttr}\npublic void Transition_{idx}_{srcSuffix}_On_{methodSuffix}_WhenGuardFalse()\n{{\n");
                negSb.Append($"    var sut = new {modelName}();\n");
                negSb.Append($"    sut.Guard{guardSuffix} = () => false;\n");
                if (t.ElseTarget is not null)
                {
                    string elseMember = modelNames.StateMembers[t.ElseTarget];
                    negSb.Append($"    var next = {call};\n");
                    negSb.Append($"    {FormatAssertEqual(framework, $"{enumName}.{elseMember}", "next")}\n");
                }
                else
                {
                    negSb.Append($"    {FormatAssertThrows(framework, "InvalidOperationException", $"() => {call}")}\n");
                }
                negSb.Append("}");
                methods.Add(ParseMemberDeclaration(negSb.ToString())!);
            }
        }

        var testClass = ClassDeclaration($"{modelClean}GeneratedTests")
            .AddModifiers(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.SealedKeyword))
            .AddMembers(methods.ToArray());

        if (framework == TestFrameworkKind.NUnit)
        {
            testClass = testClass.AddAttributeLists(AttributeList(SingletonSeparatedList(Attribute(IdentifierName("TestFixture")))));
        }

        string content = CSharpCodeEmitter.FormatCompilationUnit(
            testNs,
            new[] { "System", codeNs, frameworkUsing },
            new MemberDeclarationSyntax[] { testClass },
            $"// <auto-generated/> {framework} tests derived from {sourcePath} (domain {domain.Name}, model {model.Name}) — do not edit.");

        return new GeneratedArtifact($"{domainFilePrefix}.{modelClean}.Tests.g.cs", content);
    }

    private static GeneratedArtifact EmitServiceTests(
        DomainDecl domain,
        string domainFilePrefix,
        ServiceDecl service,
        ServiceNameMap svcNames,
        string codeNs,
        string testNs,
        TestFrameworkKind framework,
        string sourcePath)
    {
        string serviceClean = NamingHelpers.StripLeadingAt(svcNames.ServiceName);
        string testAttr = framework == TestFrameworkKind.XUnit ? "[Fact]" : "[Test]";
        string frameworkUsing = framework == TestFrameworkKind.XUnit ? "Xunit" : "NUnit.Framework";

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
            string exType = $"{serviceClean}OperationNotBuiltException";
            string assertBlock = framework == TestFrameworkKind.XUnit
                ? $"var ex = Assert.Throws<{exType}>(() => {serviceClean}Catalog.EnsureBuilt({opLit}));\nAssert.Contains({reasonLit}, ex.Reason);"
                : $"var ex = Assert.Throws<{exType}>(() => {serviceClean}Catalog.EnsureBuilt({opLit}));\nAssert.That(ex!.Reason, Does.Contain({reasonLit}));";

            methods.Add(ParseMemberDeclaration(
                $$"""
                {{testAttr}}
                public void NotBuiltOperation_{{opSuffix}}_IsRefusedWithItsReason()
                {
                    {{assertBlock}}
                }
                """)!);
        }

        var testClass = ClassDeclaration($"{serviceClean}CatalogGeneratedTests")
            .AddModifiers(Token(SyntaxKind.PublicKeyword), Token(SyntaxKind.SealedKeyword))
            .AddMembers(methods.ToArray());

        if (framework == TestFrameworkKind.NUnit)
        {
            testClass = testClass.AddAttributeLists(AttributeList(SingletonSeparatedList(Attribute(IdentifierName("TestFixture")))));
        }

        string content = CSharpCodeEmitter.FormatCompilationUnit(
            testNs,
            new[] { "System", codeNs, frameworkUsing },
            new MemberDeclarationSyntax[] { testClass },
            $"// <auto-generated/> {framework} not-built operation tests derived from {sourcePath} — do not edit.");

        return new GeneratedArtifact($"{domainFilePrefix}.{serviceClean}.Tests.g.cs", content);
    }

    private static string FormatAssertEqual(TestFrameworkKind framework, string expected, string actual) =>
        framework == TestFrameworkKind.XUnit
            ? $"Assert.Equal({expected}, {actual});"
            : $"Assert.That({actual}, Is.EqualTo({expected}));";

    private static string FormatAssertNotEqual(TestFrameworkKind framework, string notExpected, string actual) =>
        framework == TestFrameworkKind.XUnit
            ? $"Assert.NotEqual({notExpected}, {actual});"
            : $"Assert.That({actual}, Is.Not.EqualTo({notExpected}));";

    private static string FormatAssertTrue(TestFrameworkKind framework, string expr) =>
        framework == TestFrameworkKind.XUnit
            ? $"Assert.True({expr});"
            : $"Assert.That({expr}, Is.True);";

    private static string FormatAssertNull(TestFrameworkKind framework, string expr) =>
        framework == TestFrameworkKind.XUnit
            ? $"Assert.Null({expr});"
            : $"Assert.That({expr}, Is.Null);";

    private static string FormatAssertThrows(TestFrameworkKind framework, string exType, string action) =>
        framework == TestFrameworkKind.XUnit
            ? $"Assert.Throws<{exType}>({action});"
            : $"Assert.Throws<{exType}>({action});";
}
