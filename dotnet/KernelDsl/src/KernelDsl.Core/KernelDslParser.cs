using System.Collections.Immutable;
using System.Text;

#if KERNEL_DSL_EMBEDDED
namespace Everapp.KernelDsl.Embedded;
#else
namespace Everapp.KernelDsl;
#endif

/// <summary>
/// Full, zero-dependency, context-aware recursive-descent parser for Kernel DSL v1.3
/// implementing the exact formal grammar of <c>dsl_first_methodology/KERNEL_DSL.md</c> §4.
/// </summary>
public static class KernelDslParser
{
    public static ParseResult Parse(string source, string filePath = "<input>")
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        // Normalize CRLF/CR to LF so line/column offsets and spans are identical on Windows, Linux, and macOS.
        string normalized = source.Replace("\r\n", "\n").Replace("\r", "\n");
        var reader = new ParserState(normalized, filePath);
        return reader.ParseDocument();
    }

    public static CompilationResult Compile(string source, string filePath = "<input>")
    {
        ParseResult parsed = Parse(source, filePath);
        if (!parsed.Success || parsed.Document is null)
        {
            return new CompilationResult(parsed.Document, parsed.Diagnostics);
        }

        EquatableArray<KernelDiagnostic> validationDiagnostics = KernelDslValidator.Validate(parsed.Document);
        if (validationDiagnostics.IsEmpty)
        {
            return new CompilationResult(parsed.Document, parsed.Diagnostics);
        }

        var all = ImmutableArray.CreateBuilder<KernelDiagnostic>(parsed.Diagnostics.Count + validationDiagnostics.Count);
        all.AddRange(parsed.Diagnostics.AsImmutableArray());
        all.AddRange(validationDiagnostics.AsImmutableArray());
        return new CompilationResult(parsed.Document, new EquatableArray<KernelDiagnostic>(all.ToImmutable()));
    }

    private sealed class ParseException : Exception
    {
        public SourceSpan Span { get; }

        public ParseException(string message, SourceSpan span)
            : base(message)
        {
            Span = span;
        }
    }

    private sealed class ParserState
    {
        private readonly string _text;
        private readonly string _filePath;
        private int _pos;
        private int _line = 1;
        private int _col = 1;

        public ParserState(string text, string filePath)
        {
            _text = text;
            _filePath = filePath;
        }

        private bool IsAtEnd => _pos >= _text.Length;

        private char Current => _pos < _text.Length ? _text[_pos] : '\0';

        private char Peek(int offset) => (_pos + offset) < _text.Length ? _text[_pos + offset] : '\0';

        public ParseResult ParseDocument()
        {
            try
            {
                var domains = ImmutableArray.CreateBuilder<DomainDecl>();
                SkipTrivia();
                if (IsAtEnd)
                {
                    throw Error("Expected at least one 'domain' declaration.");
                }

                while (!IsAtEnd)
                {
                    domains.Add(ParseDomain());
                    SkipTrivia();
                }

                var doc = new KernelDocument(_filePath, new EquatableArray<DomainDecl>(domains.ToImmutable()));
                return new ParseResult(doc, EquatableArray<KernelDiagnostic>.Empty);
            }
            catch (ParseException ex)
            {
                var diag = new KernelDiagnostic(
                    DiagnosticIds.SyntaxError,
                    KernelDiagnosticSeverity.Error,
                    ex.Message,
                    ex.Span);
                return new ParseResult(null, new EquatableArray<KernelDiagnostic>(ImmutableArray.Create(diag)));
            }
        }

        // domain = "domain" NAME "{" domain_body "}"
        private DomainDecl ParseDomain()
        {
            var start = Mark();
            ExpectKeyword("domain");
            var name = ReadName("domain name");
            ExpectChar('{');

            string? description = null;
            var levels = ImmutableArray.CreateBuilder<LevelDecl>();
            var constraints = ImmutableArray.CreateBuilder<ConstraintDecl>();
            var wirings = ImmutableArray.CreateBuilder<WiringDecl>();

            while (true)
            {
                SkipTrivia();
                if (TryConsumeChar('}'))
                {
                    break;
                }
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of file inside 'domain' block; expected '}'.");
                }

                if (PeekKeyword("description"))
                {
                    description = ParseDescription();
                }
                else if (PeekKeyword("level"))
                {
                    levels.Add(ParseLevel());
                }
                else if (PeekKeyword("constraints"))
                {
                    constraints.AddRange(ParseConstraints());
                }
                else if (PeekKeyword("wiring"))
                {
                    wirings.Add(ParseWiring());
                }
                else
                {
                    throw Error($"Unexpected token '{PeekWordOrChar()}' inside 'domain' block; expected 'description', 'level', 'constraints', 'wiring', or '}}'.");
                }
            }

            return new DomainDecl(
                name.Name,
                name.Span,
                description,
                new EquatableArray<LevelDecl>(levels.ToImmutable()),
                new EquatableArray<ConstraintDecl>(constraints.ToImmutable()),
                new EquatableArray<WiringDecl>(wirings.ToImmutable()),
                SpanFrom(start));
        }

        private string ParseDescription()
        {
            ExpectKeyword("description");
            return ReadEscapedString().Value;
        }

        // level = "level" NAME "{" level_body+ "}"
        private LevelDecl ParseLevel()
        {
            var start = Mark();
            ExpectKeyword("level");
            var name = ReadName("level name");
            ExpectChar('{');

            var models = ImmutableArray.CreateBuilder<ModelDecl>();
            var services = ImmutableArray.CreateBuilder<ServiceDecl>();

            while (true)
            {
                SkipTrivia();
                if (TryConsumeChar('}'))
                {
                    break;
                }
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of file inside 'level' block; expected '}'.");
                }

                if (PeekKeyword("model"))
                {
                    models.Add(ParseModel());
                }
                else if (PeekKeyword("service"))
                {
                    services.Add(ParseService());
                }
                else
                {
                    throw Error($"Unexpected token '{PeekWordOrChar()}' inside 'level' block; expected 'model', 'service', or '}}'.");
                }
            }

            if (models.Count == 0 && services.Count == 0)
            {
                throw Error($"Level '{name.Name}' must contain at least one 'model' or 'service'.", SpanFrom(start));
            }

            return new LevelDecl(
                name.Name,
                name.Span,
                new EquatableArray<ModelDecl>(models.ToImmutable()),
                new EquatableArray<ServiceDecl>(services.ToImmutable()),
                SpanFrom(start));
        }

        // model = "model" NAME "{" model_body+ "}"
        private ModelDecl ParseModel()
        {
            var start = Mark();
            ExpectKeyword("model");
            var name = ReadName("model name");
            ExpectChar('{');

            string? description = null;
            var fields = ImmutableArray.CreateBuilder<FieldDecl>();
            StatesBlockDecl? states = null;
            var initials = ImmutableArray.CreateBuilder<InitialDecl>();
            var finals = ImmutableArray.CreateBuilder<FinalDecl>();
            var transitions = ImmutableArray.CreateBuilder<TransitionDecl>();
            var invariants = ImmutableArray.CreateBuilder<InvariantDecl>();
            int bodyCount = 0;

            while (true)
            {
                SkipTrivia();
                if (TryConsumeChar('}'))
                {
                    break;
                }
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of file inside 'model' block; expected '}'.");
                }

                if (PeekKeyword("description"))
                {
                    description = ParseDescription();
                    bodyCount++;
                }
                else if (PeekKeyword("fields"))
                {
                    fields.AddRange(ParseFields());
                    bodyCount++;
                }
                else if (PeekKeyword("states"))
                {
                    states = ParseStates();
                    bodyCount++;
                }
                else if (PeekKeyword("initial"))
                {
                    initials.Add(ParseInitial());
                    bodyCount++;
                }
                else if (PeekKeyword("final"))
                {
                    finals.Add(ParseFinal());
                    bodyCount++;
                }
                else if (PeekKeyword("transitions"))
                {
                    transitions.AddRange(ParseTransitions());
                    bodyCount++;
                }
                else if (PeekKeyword("invariants"))
                {
                    invariants.AddRange(ParseInvariants());
                    bodyCount++;
                }
                else
                {
                    throw Error($"Unexpected token '{PeekWordOrChar()}' inside 'model' block.");
                }
            }

            if (bodyCount == 0)
            {
                throw Error($"Model '{name.Name}' body cannot be empty.", SpanFrom(start));
            }

            return new ModelDecl(
                name.Name,
                name.Span,
                description,
                new EquatableArray<FieldDecl>(fields.ToImmutable()),
                states,
                new EquatableArray<InitialDecl>(initials.ToImmutable()),
                new EquatableArray<FinalDecl>(finals.ToImmutable()),
                new EquatableArray<TransitionDecl>(transitions.ToImmutable()),
                new EquatableArray<InvariantDecl>(invariants.ToImmutable()),
                SpanFrom(start));
        }

        // fields = "fields" "{" field+ "}"
        // field  = NAME ":" TYPE
        private ImmutableArray<FieldDecl> ParseFields()
        {
            var blockStart = Mark();
            ExpectKeyword("fields");
            ExpectChar('{');

            var result = ImmutableArray.CreateBuilder<FieldDecl>();
            while (true)
            {
                SkipTrivia();
                if (TryConsumeChar('}'))
                {
                    break;
                }
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of file inside 'fields' block; expected '}'.");
                }

                var fieldStart = Mark();
                var fieldName = ReadName("field name");
                ExpectChar(':');
                var (typeText, typeSpan) = ReadFieldType();
                result.Add(new FieldDecl(fieldName.Name, fieldName.Span, typeText, typeSpan, SpanFrom(fieldStart)));
            }

            if (result.Count == 0)
            {
                throw Error("'fields' block must declare at least one field.", SpanFrom(blockStart));
            }

            return result.ToImmutable();
        }

        // TYPE = /[A-Za-z0-9_<>,.\[\]? ]+/
        private (string Text, SourceSpan Span) ReadFieldType()
        {
            SkipHorizontalWhitespace();
            var start = Mark();
            int rawStart = _pos;

            while (!IsAtEnd)
            {
                char c = Current;
                if (c == '\n' || c == '}')
                {
                    break;
                }
                if (c == '/' && Peek(1) == '/')
                {
                    break;
                }
                if (IsFieldTypeChar(c))
                {
                    Advance();
                }
                else
                {
                    break;
                }
            }

            string raw = _text.Substring(rawStart, _pos - rawStart);
            string trimmed = raw.TrimEnd(' ', '\t');
            if (trimmed.Length == 0)
            {
                throw Error("Expected field type after ':'.", SpanFrom(start));
            }

            var span = new SourceSpan(_filePath, start.Pos, trimmed.Length, start.Line, start.Col, start.Line, start.Col + trimmed.Length);
            return (trimmed, span);
        }

        // states = "states" [ "in" NAME ] "{" state_decl ([","] state_decl)* "}"
        private StatesBlockDecl ParseStates()
        {
            var start = Mark();
            ExpectKeyword("states");

            string? stateFieldName = null;
            SourceSpan? stateFieldSpan = null;
            if (TryConsumeKeyword("in"))
            {
                var fieldRef = ReadName("state field name after 'states in'");
                stateFieldName = fieldRef.Name;
                stateFieldSpan = fieldRef.Span;
            }

            ExpectChar('{');
            var states = ImmutableArray.CreateBuilder<StateDecl>();

            while (true)
            {
                SkipTrivia();
                if (TryConsumeChar('}'))
                {
                    break;
                }
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of file inside 'states' block; expected '}'.");
                }

                var itemStart = Mark();
                var stateName = ReadName("state name");

                StateValueKind valueKind = StateValueKind.Unspecified;
                string? literalValue = null;
                SourceSpan? valueSpan = null;

                SkipTrivia();
                if (TryConsumeChar('='))
                {
                    SkipTrivia();
                    if (Current == '"')
                    {
                        var str = ReadEscapedString();
                        valueKind = StateValueKind.Literal;
                        literalValue = str.Value;
                        valueSpan = str.Span;
                    }
                    else if (PeekKeyword("none"))
                    {
                        var noneStart = Mark();
                        ExpectKeyword("none");
                        valueKind = StateValueKind.None;
                        valueSpan = SpanFrom(noneStart);
                    }
                    else
                    {
                        throw Error($"Expected string literal or 'none' after '=' for state '{stateName.Name}'.");
                    }
                }

                states.Add(new StateDecl(stateName.Name, stateName.Span, valueKind, literalValue, valueSpan, SpanFrom(itemStart)));

                SkipTrivia();
                if (TryConsumeChar(','))
                {
                    // Trailing comma before '}' is not valid per EBNF: state_decl ([","] state_decl)*
                    SkipTrivia();
                    if (Current == '}')
                    {
                        throw Error("Expected state name after ','.");
                    }
                }
            }

            if (states.Count == 0)
            {
                throw Error("'states' block must declare at least one state.", SpanFrom(start));
            }

            return new StatesBlockDecl(stateFieldName, stateFieldSpan, new EquatableArray<StateDecl>(states.ToImmutable()), SpanFrom(start));
        }

        // initial = "initial" NAME
        private InitialDecl ParseInitial()
        {
            var start = Mark();
            ExpectKeyword("initial");
            var state = ReadName("initial state name");
            return new InitialDecl(state.Name, state.Span, SpanFrom(start));
        }

        // final = "final" name_list
        private FinalDecl ParseFinal()
        {
            var start = Mark();
            ExpectKeyword("final");
            var names = ReadNameList("final state name");
            return new FinalDecl(names, SpanFrom(start));
        }

        // transitions = "transitions" "{" transition+ "}"
        private ImmutableArray<TransitionDecl> ParseTransitions()
        {
            var blockStart = Mark();
            ExpectKeyword("transitions");
            ExpectChar('{');

            var result = ImmutableArray.CreateBuilder<TransitionDecl>();
            while (true)
            {
                SkipTrivia();
                if (TryConsumeChar('}'))
                {
                    break;
                }
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of file inside 'transitions' block; expected '}'.");
                }

                result.Add(ParseTransition());
            }

            if (result.Count == 0)
            {
                throw Error("'transitions' block must declare at least one transition.", SpanFrom(blockStart));
            }

            return result.ToImmutable();
        }

        // transition = source "->" NAME "on" NAME ("(" param_list? ")")?
        //              [ "if" condition_expr ]
        //              [ "else" NAME ]
        //              [ "emits" name_list ]
        //              [ "do" name_list ]
        private TransitionDecl ParseTransition()
        {
            var start = Mark();
            SkipTrivia();

            string sourceName;
            bool isWildcard;
            SourceSpan sourceSpan;
            if (Current == '*')
            {
                var starStart = Mark();
                Advance();
                sourceName = "*";
                isWildcard = true;
                sourceSpan = SpanFrom(starStart);
            }
            else
            {
                var src = ReadName("transition source state or '*'");
                sourceName = src.Name;
                isWildcard = false;
                sourceSpan = src.Span;
            }

            ExpectSequence("->");
            var target = ReadName("transition target state");
            ExpectKeyword("on");
            var trigger = ReadName("transition trigger name");

            var parameters = EquatableArray<NameRef>.Empty;
            SkipTrivia();
            if (TryConsumeChar('('))
            {
                SkipTrivia();
                if (!TryConsumeChar(')'))
                {
                    parameters = ReadNameList("transition parameter name");
                    ExpectChar(')');
                }
            }

            string? condition = null;
            SourceSpan? conditionSpan = null;
            if (PeekTransitionClauseKeyword("if"))
            {
                ExpectKeyword("if");
                var (condText, condSpan) = ReadConditionExpr();
                condition = condText;
                conditionSpan = condSpan;
            }

            string? elseTarget = null;
            SourceSpan? elseTargetSpan = null;
            if (PeekTransitionClauseKeyword("else"))
            {
                ExpectKeyword("else");
                var elseRef = ReadName("else target state");
                elseTarget = elseRef.Name;
                elseTargetSpan = elseRef.Span;
            }

            var emits = EquatableArray<NameRef>.Empty;
            if (PeekTransitionClauseKeyword("emits"))
            {
                ExpectKeyword("emits");
                emits = ReadNameList("event name");
            }

            var actions = EquatableArray<NameRef>.Empty;
            if (PeekTransitionClauseKeyword("do"))
            {
                ExpectKeyword("do");
                actions = ReadNameList("action name");
            }

            return new TransitionDecl(
                sourceName,
                isWildcard,
                sourceSpan,
                target.Name,
                target.Span,
                trigger.Name,
                trigger.Span,
                parameters,
                condition,
                conditionSpan,
                elseTarget,
                elseTargetSpan,
                emits,
                actions,
                SpanFrom(start));
        }

        // condition_expr = /(?!\/\/|\b(?:else|emits|do)\b)[^{}\s](?:(?!\/\/|\b(?:else|emits|do)\b)[^{}\n])*/
        private (string Text, SourceSpan Span) ReadConditionExpr()
        {
            SkipHorizontalWhitespace();
            var start = Mark();

            if (IsAtEnd || Current == '\n' || Current == '{' || Current == '}' || (Current == '/' && Peek(1) == '/'))
            {
                throw Error("Condition after 'if' cannot be empty.", SpanFrom(start));
            }
            if (IsConditionStopKeywordAt(_pos))
            {
                throw Error("Condition after 'if' cannot be empty.", SpanFrom(start));
            }

            int rawStart = _pos;
            while (!IsAtEnd)
            {
                char c = Current;
                if (c == '\n' || c == '{' || c == '}')
                {
                    break;
                }
                if (c == '/' && Peek(1) == '/')
                {
                    break;
                }
                if (IsConditionStopKeywordAt(_pos))
                {
                    break;
                }
                Advance();
            }

            string raw = _text.Substring(rawStart, _pos - rawStart);
            string trimmed = raw.TrimEnd(' ', '\t');
            if (trimmed.Length == 0)
            {
                throw Error("Condition after 'if' cannot be empty.", SpanFrom(start));
            }

            var span = new SourceSpan(_filePath, start.Pos, trimmed.Length, start.Line, start.Col, start.Line, start.Col + trimmed.Length);
            return (trimmed, span);
        }

        private bool IsConditionStopKeywordAt(int index)
        {
            // Must be at a word boundary: previous char must not be an identifier char.
            if (index > 0 && IsIdentPart(_text[index - 1]))
            {
                return false;
            }
            return MatchesWholeWordAt(index, "else")
                || MatchesWholeWordAt(index, "emits")
                || MatchesWholeWordAt(index, "do");
        }

        // invariants = "invariants" "{" invariant+ "}"
        // invariant  = /(?!\/\/)[^}\s](?:(?!\/\/)[^}\n])*/
        private ImmutableArray<InvariantDecl> ParseInvariants()
        {
            var blockStart = Mark();
            ExpectKeyword("invariants");
            ExpectChar('{');

            var result = ImmutableArray.CreateBuilder<InvariantDecl>();
            while (true)
            {
                SkipTrivia();
                if (TryConsumeChar('}'))
                {
                    break;
                }
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of file inside 'invariants' block; expected '}'.");
                }

                var invStart = Mark();
                int rawStart = _pos;
                while (!IsAtEnd)
                {
                    char c = Current;
                    if (c == '\n' || c == '}')
                    {
                        break;
                    }
                    if (c == '/' && Peek(1) == '/')
                    {
                        break;
                    }
                    Advance();
                }

                string trimmed = _text.Substring(rawStart, _pos - rawStart).TrimEnd(' ', '\t');
                if (trimmed.Length > 0)
                {
                    var span = new SourceSpan(_filePath, invStart.Pos, trimmed.Length, invStart.Line, invStart.Col, invStart.Line, invStart.Col + trimmed.Length);
                    result.Add(new InvariantDecl(trimmed, span));
                }
            }

            if (result.Count == 0)
            {
                throw Error("'invariants' block must declare at least one invariant.", SpanFrom(blockStart));
            }

            return result.ToImmutable();
        }

        // service = "service" NAME "{" service_body+ "}"
        private ServiceDecl ParseService()
        {
            var start = Mark();
            ExpectKeyword("service");
            var name = ReadName("service name");
            ExpectChar('{');

            string? description = null;
            var operations = ImmutableArray.CreateBuilder<OperationDecl>();
            int bodyCount = 0;

            while (true)
            {
                SkipTrivia();
                if (TryConsumeChar('}'))
                {
                    break;
                }
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of file inside 'service' block; expected '}'.");
                }

                if (PeekKeyword("description"))
                {
                    description = ParseDescription();
                    bodyCount++;
                }
                else if (PeekKeyword("operation"))
                {
                    operations.Add(ParseOperation());
                    bodyCount++;
                }
                else
                {
                    throw Error($"Unexpected token '{PeekWordOrChar()}' inside 'service' block; expected 'description', 'operation', or '}}'.");
                }
            }

            if (bodyCount == 0)
            {
                throw Error($"Service '{name.Name}' body cannot be empty.", SpanFrom(start));
            }

            return new ServiceDecl(
                name.Name,
                name.Span,
                description,
                new EquatableArray<OperationDecl>(operations.ToImmutable()),
                SpanFrom(start));
        }

        // operation = "operation" NAME ("(" typed_param_list? ")")?
        //             [ "returns" ["many"] "(" typed_param_list ")" ]
        //             [ "status" STATUS [ "reason" STRING ] ]
        private OperationDecl ParseOperation()
        {
            var start = Mark();
            ExpectKeyword("operation");
            var name = ReadName("operation name");

            var parameters = EquatableArray<TypedParamDecl>.Empty;
            SkipTrivia();
            if (TryConsumeChar('('))
            {
                SkipTrivia();
                if (!TryConsumeChar(')'))
                {
                    parameters = ReadTypedParamList();
                    ExpectChar(')');
                }
            }

            ReturnSpecDecl? returns = null;
            if (PeekKeyword("returns"))
            {
                var retStart = Mark();
                ExpectKeyword("returns");
                bool isMany = TryConsumeKeyword("many");
                ExpectChar('(');
                SkipTrivia();
                if (Current == ')')
                {
                    throw Error("'returns (...)' must declare at least one field.");
                }
                var retFields = ReadTypedParamList();
                ExpectChar(')');
                returns = new ReturnSpecDecl(isMany, retFields, SpanFrom(retStart));
            }

            bool hasExplicitStatus = false;
            OperationStatus status = OperationStatus.Ready;
            SourceSpan? statusSpan = null;
            string? reason = null;
            SourceSpan? reasonSpan = null;

            if (PeekKeyword("status"))
            {
                ExpectKeyword("status");
                hasExplicitStatus = true;
                (status, statusSpan) = ReadOperationStatus();

                if (PeekKeyword("reason"))
                {
                    ExpectKeyword("reason");
                    var str = ReadEscapedString();
                    reason = str.Value;
                    reasonSpan = str.Span;
                }
            }

            return new OperationDecl(
                name.Name,
                name.Span,
                parameters,
                returns,
                hasExplicitStatus,
                status,
                statusSpan,
                reason,
                reasonSpan,
                SpanFrom(start));
        }

        private (OperationStatus Status, SourceSpan Span) ReadOperationStatus()
        {
            SkipTrivia();
            var start = Mark();
            int rawStart = _pos;
            while (!IsAtEnd && (IsIdentPart(Current) || Current == '-'))
            {
                Advance();
            }
            string raw = _text.Substring(rawStart, _pos - rawStart);
            var span = SpanFrom(start);
            return raw switch
            {
                "ready" => (OperationStatus.Ready, span),
                "in-progress" => (OperationStatus.InProgress, span),
                "not-built" => (OperationStatus.NotBuilt, span),
                _ => throw Error($"Invalid status '{raw}'; expected 'ready', 'in-progress', or 'not-built'.", span)
            };
        }

        private EquatableArray<TypedParamDecl> ReadTypedParamList()
        {
            var items = ImmutableArray.CreateBuilder<TypedParamDecl>();
            while (true)
            {
                var pStart = Mark();
                var pName = ReadName("parameter name");
                string? typeText = null;
                SourceSpan? typeSpan = null;

                SkipTrivia();
                if (TryConsumeChar(':'))
                {
                    (typeText, typeSpan) = ReadParamType();
                }

                items.Add(new TypedParamDecl(pName.Name, pName.Span, typeText, typeSpan, SpanFrom(pStart)));

                SkipTrivia();
                if (!TryConsumeChar(','))
                {
                    break;
                }
            }

            return new EquatableArray<TypedParamDecl>(items.ToImmutable());
        }

        // PARAM_TYPE = /[A-Za-z0-9_.<>\[\]?]+/
        private (string Text, SourceSpan Span) ReadParamType()
        {
            SkipTrivia();
            var start = Mark();
            int rawStart = _pos;
            while (!IsAtEnd && IsParamTypeChar(Current))
            {
                Advance();
            }
            if (_pos == rawStart)
            {
                throw Error("Expected parameter type after ':'.", SpanFrom(start));
            }
            return (_text.Substring(rawStart, _pos - rawStart), SpanFrom(start));
        }

        // wiring   = "wiring" NAME "{" [description] "from" endpoint "to" endpoint "}"
        // endpoint = NAME "." NAME "." NAME
        private WiringDecl ParseWiring()
        {
            var start = Mark();
            ExpectKeyword("wiring");
            var name = ReadName("wiring name");
            ExpectChar('{');

            string? description = null;
            if (PeekKeyword("description"))
            {
                description = ParseDescription();
            }

            ExpectKeyword("from");
            var from = ParseEndpoint();
            ExpectKeyword("to");
            var to = ParseEndpoint();
            ExpectChar('}');

            return new WiringDecl(name.Name, name.Span, description, from, to, SpanFrom(start));
        }

        private EndpointRef ParseEndpoint()
        {
            var start = Mark();
            var service = ReadName("service name in wiring endpoint");
            ExpectChar('.');
            var op = ReadName("operation name in wiring endpoint");
            ExpectChar('.');
            var field = ReadName("field name in wiring endpoint");
            return new EndpointRef(service.Name, op.Name, field.Name, SpanFrom(start));
        }

        // constraints = "constraints" "{" constraint+ "}"
        // constraint  = ("forbid" | "allow") "imports" "from" ("package" PATTERN | "domain" NAME)
        private ImmutableArray<ConstraintDecl> ParseConstraints()
        {
            var blockStart = Mark();
            ExpectKeyword("constraints");
            ExpectChar('{');

            var result = ImmutableArray.CreateBuilder<ConstraintDecl>();
            while (true)
            {
                SkipTrivia();
                if (TryConsumeChar('}'))
                {
                    break;
                }
                if (IsAtEnd)
                {
                    throw Error("Unexpected end of file inside 'constraints' block; expected '}'.");
                }

                var cStart = Mark();
                ConstraintKind kind;
                if (TryConsumeKeyword("forbid"))
                {
                    kind = ConstraintKind.Forbid;
                }
                else if (TryConsumeKeyword("allow"))
                {
                    kind = ConstraintKind.Allow;
                }
                else
                {
                    throw Error($"Expected 'forbid' or 'allow' inside 'constraints' block, found '{PeekWordOrChar()}'.");
                }

                ExpectKeyword("imports");
                ExpectKeyword("from");

                ConstraintTargetKind targetKind;
                string target;
                if (TryConsumeKeyword("package"))
                {
                    targetKind = ConstraintTargetKind.Package;
                    target = ReadPattern();
                }
                else if (TryConsumeKeyword("domain"))
                {
                    targetKind = ConstraintTargetKind.Domain;
                    target = ReadName("domain name").Name;
                }
                else
                {
                    throw Error($"Expected 'package' or 'domain' after 'imports from', found '{PeekWordOrChar()}'.");
                }

                result.Add(new ConstraintDecl(kind, targetKind, target, SpanFrom(cStart)));
            }

            if (result.Count == 0)
            {
                throw Error("'constraints' block must declare at least one constraint.", SpanFrom(blockStart));
            }

            return result.ToImmutable();
        }

        // PATTERN = /[A-Za-z0-9_.*]+/
        private string ReadPattern()
        {
            SkipTrivia();
            var start = Mark();
            int rawStart = _pos;
            while (!IsAtEnd && IsPatternChar(Current))
            {
                Advance();
            }
            if (_pos == rawStart)
            {
                throw Error("Expected package pattern.", SpanFrom(start));
            }
            return _text.Substring(rawStart, _pos - rawStart);
        }

        private EquatableArray<NameRef> ReadNameList(string what)
        {
            var items = ImmutableArray.CreateBuilder<NameRef>();
            items.Add(ReadName(what));
            while (true)
            {
                SkipTrivia();
                if (!TryConsumeChar(','))
                {
                    break;
                }
                items.Add(ReadName(what));
            }
            return new EquatableArray<NameRef>(items.ToImmutable());
        }

        private NameRef ReadName(string what)
        {
            SkipTrivia();
            var start = Mark();
            if (IsAtEnd || !IsIdentStart(Current))
            {
                throw Error($"Expected {what}, found '{PeekWordOrChar()}'.", SpanFrom(start));
            }

            int rawStart = _pos;
            Advance();
            while (!IsAtEnd && IsIdentPart(Current))
            {
                Advance();
            }
            return new NameRef(_text.Substring(rawStart, _pos - rawStart), SpanFrom(start));
        }

        private (string Value, SourceSpan Span) ReadEscapedString()
        {
            SkipTrivia();
            var start = Mark();
            if (Current != '"')
            {
                throw Error($"Expected string literal '\"...\"', found '{PeekWordOrChar()}'.", SpanFrom(start));
            }

            Advance(); // opening '"'
            var sb = new StringBuilder();
            while (!IsAtEnd && Current != '"')
            {
                if (Current == '\n')
                {
                    throw Error("Unterminated string literal.", SpanFrom(start));
                }
                if (Current == '\\')
                {
                    Advance();
                    if (IsAtEnd)
                    {
                        throw Error("Unterminated escape sequence in string literal.", SpanFrom(start));
                    }
                    char esc = Current;
                    Advance();
                    sb.Append(esc switch
                    {
                        '"' => '"',
                        '\\' => '\\',
                        'n' => '\n',
                        'r' => '\r',
                        't' => '\t',
                        _ => esc
                    });
                }
                else
                {
                    sb.Append(Current);
                    Advance();
                }
            }

            if (Current != '"')
            {
                throw Error("Unterminated string literal.", SpanFrom(start));
            }
            Advance(); // closing '"'
            return (sb.ToString(), SpanFrom(start));
        }

        // Checks whether `keyword` appears next AND is NOT immediately followed by "->" (which would mean
        // a state named `if`/`else`/`emits`/`do` starting the next transition).
        private bool PeekTransitionClauseKeyword(string keyword)
        {
            var saved = Mark();
            SkipTrivia();
            bool match = MatchesWholeWordAt(_pos, keyword);
            if (match)
            {
                int after = _pos + keyword.Length;
                int probe = SkipTriviaFrom(after);
                if (probe + 1 < _text.Length && _text[probe] == '-' && _text[probe + 1] == '>')
                {
                    match = false;
                }
            }
            Restore(saved);
            return match;
        }

        private bool PeekKeyword(string keyword)
        {
            var saved = Mark();
            SkipTrivia();
            bool match = MatchesWholeWordAt(_pos, keyword);
            Restore(saved);
            return match;
        }

        private bool TryConsumeKeyword(string keyword)
        {
            var saved = Mark();
            SkipTrivia();
            if (MatchesWholeWordAt(_pos, keyword))
            {
                for (int i = 0; i < keyword.Length; i++)
                {
                    Advance();
                }
                return true;
            }
            Restore(saved);
            return false;
        }

        private void ExpectKeyword(string keyword)
        {
            SkipTrivia();
            var start = Mark();
            if (!MatchesWholeWordAt(_pos, keyword))
            {
                throw Error($"Expected keyword '{keyword}', found '{PeekWordOrChar()}'.", SpanFrom(start));
            }
            for (int i = 0; i < keyword.Length; i++)
            {
                Advance();
            }
        }

        private bool TryConsumeChar(char expected)
        {
            SkipTrivia();
            if (!IsAtEnd && Current == expected)
            {
                Advance();
                return true;
            }
            return false;
        }

        private void ExpectChar(char expected)
        {
            SkipTrivia();
            var start = Mark();
            if (IsAtEnd || Current != expected)
            {
                throw Error($"Expected '{expected}', found '{PeekWordOrChar()}'.", SpanFrom(start));
            }
            Advance();
        }

        private void ExpectSequence(string seq)
        {
            SkipTrivia();
            var start = Mark();
            for (int i = 0; i < seq.Length; i++)
            {
                if (Peek(i) != seq[i])
                {
                    throw Error($"Expected '{seq}', found '{PeekWordOrChar()}'.", SpanFrom(start));
                }
            }
            for (int i = 0; i < seq.Length; i++)
            {
                Advance();
            }
        }

        private void SkipTrivia()
        {
            while (!IsAtEnd)
            {
                if (char.IsWhiteSpace(Current))
                {
                    Advance();
                }
                else if (Current == '/' && Peek(1) == '/')
                {
                    while (!IsAtEnd && Current != '\n')
                    {
                        Advance();
                    }
                }
                else
                {
                    break;
                }
            }
        }

        private int SkipTriviaFrom(int idx)
        {
            while (idx < _text.Length)
            {
                if (char.IsWhiteSpace(_text[idx]))
                {
                    idx++;
                }
                else if (_text[idx] == '/' && (idx + 1) < _text.Length && _text[idx + 1] == '/')
                {
                    while (idx < _text.Length && _text[idx] != '\n')
                    {
                        idx++;
                    }
                }
                else
                {
                    break;
                }
            }
            return idx;
        }

        private void SkipHorizontalWhitespace()
        {
            while (!IsAtEnd && (Current == ' ' || Current == '\t'))
            {
                Advance();
            }
        }

        private bool MatchesWholeWordAt(int index, string word)
        {
            if (index + word.Length > _text.Length)
            {
                return false;
            }
            for (int i = 0; i < word.Length; i++)
            {
                if (_text[index + i] != word[i])
                {
                    return false;
                }
            }
            int end = index + word.Length;
            return end >= _text.Length || !IsIdentPart(_text[end]);
        }

        private string PeekWordOrChar()
        {
            if (IsAtEnd)
            {
                return "<EOF>";
            }
            if (IsIdentStart(Current))
            {
                int end = _pos + 1;
                while (end < _text.Length && IsIdentPart(_text[end]))
                {
                    end++;
                }
                return _text.Substring(_pos, end - _pos);
            }
            return Current.ToString();
        }

        private void Advance()
        {
            if (_pos < _text.Length)
            {
                if (_text[_pos] == '\n')
                {
                    _line++;
                    _col = 1;
                }
                else
                {
                    _col++;
                }
                _pos++;
            }
        }

        private readonly record struct Position(int Pos, int Line, int Col);

        private Position Mark() => new(_pos, _line, _col);

        private void Restore(Position p)
        {
            _pos = p.Pos;
            _line = p.Line;
            _col = p.Col;
        }

        private SourceSpan SpanFrom(Position start)
        {
            int len = Math.Max(1, _pos - start.Pos);
            return new SourceSpan(_filePath, start.Pos, len, start.Line, start.Col, _line, _col);
        }

        private ParseException Error(string message, SourceSpan? span = null)
        {
            var effective = span ?? new SourceSpan(_filePath, _pos, 1, _line, _col, _line, _col + 1);
            return new ParseException(message, effective);
        }

        private static bool IsIdentStart(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '_';

        private static bool IsIdentPart(char c) => IsIdentStart(c) || (c >= '0' && c <= '9');

        private static bool IsFieldTypeChar(char c) =>
            IsIdentPart(c) || c == '<' || c == '>' || c == ',' || c == '.' || c == '[' || c == ']' || c == '?' || c == ' ';

        private static bool IsParamTypeChar(char c) =>
            IsIdentPart(c) || c == '.' || c == '<' || c == '>' || c == '[' || c == ']' || c == '?';

        private static bool IsPatternChar(char c) => IsIdentPart(c) || c == '.' || c == '*';
    }
}
