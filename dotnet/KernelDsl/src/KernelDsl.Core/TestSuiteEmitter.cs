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
/// Derives xUnit or NUnit 4 test suites from Kernel DSL v1.3 models per <c>KERNEL_DSL.md</c> §5.2 &amp; §5.4:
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

        foreach (DomainDecl domain in document.Domains)
        {
            string codeNs = NamingHelpers.ResolveDomainNamespace(domain, options);
            string testNs = $"{codeNs}.Tests";

            foreach (LevelDecl level in domain.Levels)
            {
                foreach (ModelDecl model in level.Models)
                {
                    if (model.States is null || model.States.States.IsEmpty)
                    {
                        continue;
                    }
                    artifacts.Add(EmitModelTests(domain, model, codeNs, testNs, framework, document.FilePath));
                }

                foreach (ServiceDecl service in level.Services)
                {
                    if (service.Operations.Any(o => o.Status == OperationStatus.NotBuilt))
                    {
                        artifacts.Add(EmitServiceTests(domain, service, codeNs, testNs, framework, document.FilePath));
                    }
                }
            }
        }

        return artifacts;
    }

    private static GeneratedArtifact EmitModelTests(
        DomainDecl domain,
        ModelDecl model,
        string codeNs,
        string testNs,
        TestFrameworkKind framework,
        string sourcePath)
    {
        string modelName = NamingHelpers.ToPascalCase(model.Name);
        string enumName = NamingHelpers.ResolveStateEnumName(model);
        string statePropName = NamingHelpers.ResolveStatePropertyName(model);
        string initialMember = NamingHelpers.ToPascalCase(model.EffectiveInitialState!);
        EquatableArray<TransitionDecl> expanded = KernelDslExpander.ExpandTransitions(model);

        string testAttr = framework == TestFrameworkKind.XUnit ? "[Fact]" : "[Test]";
        string assertEqual = framework == TestFrameworkKind.XUnit ? "Assert.Equal" : "Assert.That";
        string frameworkUsing = framework == TestFrameworkKind.XUnit ? "Xunit" : "NUnit.Framework";

        var methods = new List<MemberDeclarationSyntax>();

        // 1. Initial state test
        methods.Add(ParseMemberDeclaration(
            $$"""
            {{testAttr}}
            public void StartsInInitialState()
            {
                var sut = new {{modelName}}();
                {{FormatAssertEqual(framework, $"{enumName}.{initialMember}", $"sut.{statePropName}")}}
            }
            """)!);

        // 2. Expanded transition table count test
        methods.Add(ParseMemberDeclaration(
            $$"""
            {{testAttr}}
            public void TransitionTableMatchesExpandedModel()
            {
                {{FormatAssertEqual(framework, expanded.Count.ToString(), $"{modelName}.TransitionTable.Count")}}
            }
            """)!);

        // 3. Final state refusal test (one check per final state per trigger, via AllowedTargets & IsFinal)
        var finalStates = model.Finals.SelectMany(f => f.States).Select(s => s.Name).Distinct(StringComparer.Ordinal).ToList();
        if (finalStates.Count > 0)
        {
            var sb = new StringBuilder();
            sb.Append($"{testAttr}\npublic void FinalStatesHaveNoOutgoingTransitions()\n{{\n");
            foreach (string fs in finalStates)
            {
                string fsMember = NamingHelpers.ToPascalCase(fs);
                sb.Append($"    {FormatAssertTrue(framework, $"{enumName}.{fsMember}.IsFinal()")}\n");
                sb.Append($"    foreach (var rule in {modelName}.TransitionTable)\n    {{\n");
                sb.Append($"        {FormatAssertNotEqual(framework, $"{enumName}.{fsMember}", "rule.From")}\n");
                sb.Append("    }\n");
            }
            sb.Append("}");
            methods.Add(ParseMemberDeclaration(sb.ToString())!);
        }

        // 4. Wire value round-trip test (when state values are declared)
        bool hasWireValues = model.States!.States.Any(s => s.ValueKind != StateValueKind.Unspecified);
        if (hasWireValues)
        {
            var sb = new StringBuilder();
            sb.Append($"{testAttr}\npublic void WireValuesRoundTripCleanly()\n{{\n");
            foreach (StateDecl s in model.States.States)
            {
                string member = NamingHelpers.ToPascalCase(s.Name);
                if (s.ValueKind == StateValueKind.None)
                {
                    sb.Append($"    {FormatAssertNull(framework, $"{enumName}.{member}.ToWireValue()")}\n");
                    sb.Append($"    {FormatAssertTrue(framework, $"{enumName}Extensions.TryParseWireValue(null, out var parsed{member})")}\n");
                    sb.Append($"    {FormatAssertEqual(framework, $"{enumName}.{member}", $"parsed{member}")}\n");
                }
                else if (s.ValueKind == StateValueKind.Literal && s.LiteralValue is not null)
                {
                    string lit = NamingHelpers.EscapeStringLiteral(s.LiteralValue);
                    sb.Append($"    {FormatAssertEqual(framework, lit, $"{enumName}.{member}.ToWireValue()")}\n");
                    sb.Append($"    {FormatAssertTrue(framework, $"{enumName}Extensions.TryParseWireValue({lit}, out var parsed{member})")}\n");
                    sb.Append($"    {FormatAssertEqual(framework, $"{enumName}.{member}", $"parsed{member}")}\n");
                }
            }
            sb.Append("}");
            methods.Add(ParseMemberDeclaration(sb.ToString())!);
        }

        // 5. Direct transitions from initial state (positive + guard/else branch tests)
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
            string methodName = NamingHelpers.ToPascalCase(t.Trigger);
            string targetMember = NamingHelpers.ToPascalCase(t.Target);
            string call = isMultiTarget ? $"sut.{methodName}({enumName}.{targetMember})" : $"sut.{methodName}()";

            var posSb = new StringBuilder();
            posSb.Append($"{testAttr}\npublic void Transition_{idx}_{NamingHelpers.ToPascalCase(t.Source)}_To_{targetMember}_On_{methodName}_Succeeds()\n{{\n");
            posSb.Append($"    var sut = new {modelName}();\n");
            if (NamingHelpers.IsSingleIdentifier(t.Condition))
            {
                posSb.Append($"    sut.Guard{NamingHelpers.ToPascalCase(t.Condition!.Trim())} = () => true;\n");
            }
            posSb.Append($"    var next = {call};\n");
            posSb.Append($"    {FormatAssertEqual(framework, $"{enumName}.{targetMember}", "next")}\n");
            posSb.Append($"    {FormatAssertEqual(framework, $"{enumName}.{targetMember}", $"sut.{statePropName}")}\n");
            posSb.Append("}");
            methods.Add(ParseMemberDeclaration(posSb.ToString())!);

            if (NamingHelpers.IsSingleIdentifier(t.Condition))
            {
                string predPascal = NamingHelpers.ToPascalCase(t.Condition!.Trim());
                var negSb = new StringBuilder();
                negSb.Append($"{testAttr}\npublic void Transition_{idx}_{NamingHelpers.ToPascalCase(t.Source)}_On_{methodName}_WhenGuardFalse()\n{{\n");
                negSb.Append($"    var sut = new {modelName}();\n");
                negSb.Append($"    sut.Guard{predPascal} = () => false;\n");
                if (t.ElseTarget is not null)
                {
                    string elseMember = NamingHelpers.ToPascalCase(t.ElseTarget);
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

        var testClass = ClassDeclaration($"{modelName}GeneratedTests")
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

        _ = assertEqual;
        return new GeneratedArtifact($"{domain.Name}.{modelName}.Tests.g.cs", content);
    }

    private static GeneratedArtifact EmitServiceTests(
        DomainDecl domain,
        ServiceDecl service,
        string codeNs,
        string testNs,
        TestFrameworkKind framework,
        string sourcePath)
    {
        string serviceName = NamingHelpers.ToPascalCase(service.Name);
        string testAttr = framework == TestFrameworkKind.XUnit ? "[Fact]" : "[Test]";
        string frameworkUsing = framework == TestFrameworkKind.XUnit ? "Xunit" : "NUnit.Framework";

        var methods = new List<MemberDeclarationSyntax>();
        foreach (OperationDecl op in service.Operations)
        {
            if (op.Status != OperationStatus.NotBuilt)
            {
                continue;
            }
            string opPascal = NamingHelpers.ToPascalCase(op.Name);
            string opLit = NamingHelpers.EscapeStringLiteral(op.Name);
            string reasonLit = NamingHelpers.EscapeStringLiteral(op.Reason ?? "");
            string exType = $"{serviceName}OperationNotBuiltException";
            string assertBlock = framework == TestFrameworkKind.XUnit
                ? $"var ex = Assert.Throws<{exType}>(() => {serviceName}Catalog.EnsureBuilt({opLit}));\nAssert.Contains({reasonLit}, ex.Reason);"
                : $"var ex = Assert.Throws<{exType}>(() => {serviceName}Catalog.EnsureBuilt({opLit}));\nAssert.That(ex!.Reason, Does.Contain({reasonLit}));";

            methods.Add(ParseMemberDeclaration(
                $$"""
                {{testAttr}}
                public void NotBuiltOperation_{{opPascal}}_IsRefusedWithItsReason()
                {
                    {{assertBlock}}
                }
                """)!);
        }

        var testClass = ClassDeclaration($"{serviceName}CatalogGeneratedTests")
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

        return new GeneratedArtifact($"{domain.Name}.{serviceName}.Tests.g.cs", content);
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
