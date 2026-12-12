using Superpower;
using Superpower.Display;
using Superpower.Parsers;
using Superpower.Tokenizers;

namespace Everapp.Parser;

public sealed record TransitionModel(string Action, string FromState, string ToState);

public sealed record DomainModel(
    string Name,
    IReadOnlyList<string> States,
    IReadOnlyList<TransitionModel> Transitions);

public enum DslToken
{
    [Token(Example = "domain")]
    DomainKeyword,

    [Token(Example = "states")]
    StatesKeyword,

    [Token(Example = "transitions")]
    TransitionsKeyword,

    [Token(Example = "identifier")]
    Identifier,

    [Token(Example = "{")]
    LBrace,

    [Token(Example = "}")]
    RBrace,

    [Token(Example = ",")]
    Comma,

    [Token(Example = ":")]
    Colon,

    [Token(Example = "->")]
    Arrow
}

/// <summary>
/// Pure-.NET grammar-hosted lexer and parser for the minimal Kernel-DSL subset,
/// built with Superpower (zero Java, zero external code-generation step).
///
/// Grammar:
///   domain      := 'domain' ID '{' states transitions '}'
///   states      := 'states' '{' ID (',' ID)* '}'
///   transitions := 'transitions' '{' transition* '}'
///   transition  := ID ':' ID '->' ID
/// </summary>
public static class DslParser
{
    private static readonly Tokenizer<DslToken> Tokenizer = new TokenizerBuilder<DslToken>()
        .Ignore(Span.WhiteSpace)
        .Ignore(Comment.CPlusPlusStyle)
        .Match(Span.EqualTo("->"), DslToken.Arrow)
        .Match(Character.EqualTo('{'), DslToken.LBrace)
        .Match(Character.EqualTo('}'), DslToken.RBrace)
        .Match(Character.EqualTo(','), DslToken.Comma)
        .Match(Character.EqualTo(':'), DslToken.Colon)
        .Match(Span.EqualTo("domain"), DslToken.DomainKeyword, requireDelimiters: true)
        .Match(Span.EqualTo("states"), DslToken.StatesKeyword, requireDelimiters: true)
        .Match(Span.EqualTo("transitions"), DslToken.TransitionsKeyword, requireDelimiters: true)
        .Match(Identifier.CStyle, DslToken.Identifier, requireDelimiters: true)
        .Build();

    private static readonly TokenListParser<DslToken, string> Id =
        Token.EqualTo(DslToken.Identifier).Select(t => t.ToStringValue());

    private static readonly TokenListParser<DslToken, string[]> StatesBlock =
        from kw in Token.EqualTo(DslToken.StatesKeyword)
        from open in Token.EqualTo(DslToken.LBrace)
        from ids in Id.AtLeastOnceDelimitedBy(Token.EqualTo(DslToken.Comma))
        from close in Token.EqualTo(DslToken.RBrace)
        select ids;

    private static readonly TokenListParser<DslToken, TransitionModel> Transition =
        from action in Id
        from colon in Token.EqualTo(DslToken.Colon)
        from fromState in Id
        from arrow in Token.EqualTo(DslToken.Arrow)
        from toState in Id
        select new TransitionModel(action, fromState, toState);

    private static readonly TokenListParser<DslToken, TransitionModel[]> TransitionsBlock =
        from kw in Token.EqualTo(DslToken.TransitionsKeyword)
        from open in Token.EqualTo(DslToken.LBrace)
        from items in Transition.Many()
        from close in Token.EqualTo(DslToken.RBrace)
        select items;

    private static readonly TokenListParser<DslToken, DomainModel> Domain =
        from kw in Token.EqualTo(DslToken.DomainKeyword)
        from name in Id
        from open in Token.EqualTo(DslToken.LBrace)
        from states in StatesBlock
        from transitions in TransitionsBlock
        from close in Token.EqualTo(DslToken.RBrace)
        select new DomainModel(name, states, transitions);

    private static readonly TokenListParser<DslToken, DomainModel> Document =
        Domain.AtEnd();

    public static DomainModel Parse(string source)
    {
        var tokens = Tokenizer.Tokenize(source);
        DomainModel model = Document.Parse(tokens);
        Validate(model);
        return model;
    }

    public static void Validate(DomainModel model)
    {
        var declaredStates = new HashSet<string>(StringComparer.Ordinal);
        foreach (string state in model.States)
        {
            if (!declaredStates.Add(state))
            {
                throw new InvalidOperationException(
                    $"Domain '{model.Name}' declares duplicate state '{state}'.");
            }
        }

        var declaredActions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (TransitionModel t in model.Transitions)
        {
            if (!declaredActions.Add(t.Action))
            {
                throw new InvalidOperationException(
                    $"Domain '{model.Name}' declares duplicate transition action '{t.Action}'.");
            }
            if (!declaredStates.Contains(t.FromState))
            {
                throw new InvalidOperationException(
                    $"Transition '{t.Action}' references undeclared source state '{t.FromState}'. Declared states: [{string.Join(", ", model.States)}].");
            }
            if (!declaredStates.Contains(t.ToState))
            {
                throw new InvalidOperationException(
                    $"Transition '{t.Action}' references undeclared target state '{t.ToState}'. Declared states: [{string.Join(", ", model.States)}].");
            }
        }
    }
}
