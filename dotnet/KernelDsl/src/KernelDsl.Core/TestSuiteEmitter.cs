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
/// Derives collision-free xUnit or NUnit 4 test suites from one or more Kernel DSL v1.3 documents
/// per <c>KERNEL_DSL.md</c> §5.2 &amp; §5.4.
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
                string testNs = $"{codeNs}.Tests";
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
                        artifacts.Add(EmitModelTests(domain, domainFilePrefix, fileScope, testTypeScope, model, modelNames, codeNs, testNs, framework, document.FilePath));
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

        string testAttr = framework == TestFrameworkKind.XUnit ? "[Fact]" : "[Test]";
        string frameworkUsing = framework == TestFrameworkKind.XUnit ? "Xunit" : "NUnit.Framework";

        var methods = new List<MemberDeclarationSyntax>();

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

        string tableTest = methodScope.Reserve("TransitionTableMatchesExpandedModel");
        methods.Add(ParseMemberDeclaration(
            $$"""
            {{testAttr}}
            public void {{tableTest}}()
            {
                {{FormatAssertEqual(framework, expanded.Count.ToString(), $"{qualModel}.TransitionTable.Count")}}
            }
            """)!);

        var finalStates = model.Finals.SelectMany(f => f.States).Select(s => s.Name).Distinct(StringComparer.Ordinal).ToList();
        if (finalStates.Count > 0)
        {
            string finalTest = methodScope.Reserve("FinalStatesHaveNoOutgoingTransitions");
            var sb = new StringBuilder();
            sb.Append($"{testAttr}\npublic void {finalTest}()\n{{\n");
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
        }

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
            string call = isMultiTarget ? $"sut.{methodName}({qualEnum}.{targetMember})" : $"sut.{methodName}()";

            string posName = methodScope.Reserve($"Transition_{idx}_{srcSuffix}_To_{targetSuffix}_On_{methodSuffix}_Succeeds");
            var posSb = new StringBuilder();
            posSb.Append($"{testAttr}\npublic void {posName}()\n{{\n");
            posSb.Append($"    var sut = new {qualModel}();\n");
            if (NamingHelpers.IsSingleIdentifier(t.Condition))
            {
                GuardSymbolNames g = modelNames.Guards[t.Condition!.Trim()];
                posSb.Append($"    sut.{g.PropertyName} = () => true;\n");
            }
            posSb.Append($"    var next = {call};\n");
            posSb.Append($"    {FormatAssertEqual(framework, $"{qualEnum}.{targetMember}", "next")}\n");
            posSb.Append($"    {FormatAssertEqual(framework, $"{qualEnum}.{targetMember}", $"sut.{statePropName}")}\n");
            posSb.Append("}");
            methods.Add(ParseMemberDeclaration(posSb.ToString())!);

            if (NamingHelpers.IsSingleIdentifier(t.Condition))
            {
                GuardSymbolNames g = modelNames.Guards[t.Condition!.Trim()];
                string negName = methodScope.Reserve($"Transition_{idx}_{srcSuffix}_On_{methodSuffix}_WhenGuardFalse");
                var negSb = new StringBuilder();
                negSb.Append($"{testAttr}\npublic void {negName}()\n{{\n");
                negSb.Append($"    var sut = new {qualModel}();\n");
                negSb.Append($"    sut.{g.PropertyName} = () => false;\n");
                if (t.ElseTarget is not null)
                {
                    string elseMember = modelNames.StateMembers[t.ElseTarget];
                    negSb.Append($"    var next = {call};\n");
                    negSb.Append($"    {FormatAssertEqual(framework, $"{qualEnum}.{elseMember}", "next")}\n");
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
            testClass = testClass.AddAttributeLists(AttributeList(SingletonSeparatedList(Attribute(IdentifierName("TestFixture")))));
        }

        string content = CSharpCodeEmitter.FormatCompilationUnit(
            testNs,
            new[] { frameworkUsing },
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
        string testAttr = framework == TestFrameworkKind.XUnit ? "[Fact]" : "[Test]";
        string frameworkUsing = framework == TestFrameworkKind.XUnit ? "Xunit" : "NUnit.Framework";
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
                ? $"var ex = Assert.Throws<{qualExType}>(() => {qualCatalog}.EnsureBuilt({opLit}));\nAssert.Contains({reasonLit}, ex.Reason);"
                : $"var ex = Assert.Throws<{qualExType}>(() => {qualCatalog}.EnsureBuilt({opLit}));\nAssert.That(ex!.Reason, Does.Contain({reasonLit}));";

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
            testClass = testClass.AddAttributeLists(AttributeList(SingletonSeparatedList(Attribute(IdentifierName("TestFixture")))));
        }

        string content = CSharpCodeEmitter.FormatCompilationUnit(
            testNs,
            new[] { frameworkUsing },
            new MemberDeclarationSyntax[] { testClass },
            $"// <auto-generated/> {framework} not-built operation tests derived from {sourcePath} — do not edit.");

        string fileName = fileScope.ReserveFileName($"{domainFilePrefix}.{svcNames.ServiceStem}.Tests", ".g.cs");
        return new GeneratedArtifact(fileName, content);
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
        $"Assert.Throws<{exType}>({action});";
}
