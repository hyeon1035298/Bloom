using System.Collections.Generic;
using System.Globalization;

namespace Bloom.Board.OpenUi;

/// A precedence-climbing parser for one statement's expression (spec/language.md, sections 1.5 and 1.6). It never
/// fails on bad input: an unexpected token reads as null and is skipped. Nesting deeper than MaxExpressionDepth is
/// refused with depth-limit before the stack could run out.
internal sealed class OpenUiExpressionParser
{
    private const int PrecTernary = 1;
    private const int PrecOr = 2;
    private const int PrecAnd = 3;
    private const int PrecEquality = 4;
    private const int PrecCompare = 5;
    private const int PrecAdd = 6;
    private const int PrecMultiply = 7;
    private const int PrecUnary = 8;
    private const int PrecMember = 9;

    private static readonly OpenUiToken EndToken = new(OpenUiTokenKind.End);

    private readonly IReadOnlyList<OpenUiToken> _tokens;
    private int _pos;
    private int _depth;

    private OpenUiExpressionParser(IReadOnlyList<OpenUiToken> tokens) => _tokens = tokens;

    public static OpenUiAst Parse(IReadOnlyList<OpenUiToken> tokens) => new OpenUiExpressionParser(tokens).Expression(0);

    private OpenUiToken Current => _pos < _tokens.Count ? _tokens[_pos] : EndToken;

    private OpenUiToken PeekNext => _pos + 1 < _tokens.Count ? _tokens[_pos + 1] : EndToken;

    private OpenUiToken Advance()
    {
        var token = Current;
        _pos++;
        return token;
    }

    private void Eat(OpenUiTokenKind kind)
    {
        if (Current.Kind == kind) _pos++;
    }

    private static int InfixPrecedence(OpenUiTokenKind kind) => kind switch
    {
        OpenUiTokenKind.Question => PrecTernary,
        OpenUiTokenKind.Or => PrecOr,
        OpenUiTokenKind.And => PrecAnd,
        OpenUiTokenKind.EqualEqual or OpenUiTokenKind.NotEqual => PrecEquality,
        OpenUiTokenKind.Greater or OpenUiTokenKind.Less or OpenUiTokenKind.GreaterEqual or OpenUiTokenKind.LessEqual => PrecCompare,
        OpenUiTokenKind.Plus or OpenUiTokenKind.Minus => PrecAdd,
        OpenUiTokenKind.Star or OpenUiTokenKind.Slash or OpenUiTokenKind.Percent => PrecMultiply,
        OpenUiTokenKind.Dot or OpenUiTokenKind.LBracket => PrecMember,
        _ => 0,
    };

    private OpenUiAst Expression(int minPrecedence)
    {
        if (++_depth > OpenUiLimits.MaxExpressionDepth)
        {
            throw new OpenUiLimitException(OpenUiErrorCodes.DepthLimit,
                "An expression nests deeper than " + OpenUiLimits.MaxExpressionDepth.ToString(CultureInfo.InvariantCulture) + " levels");
        }
        var left = Prefix();
        while (InfixPrecedence(Current.Kind) > minPrecedence) left = Infix(left);
        _depth--;
        return left;
    }

    private OpenUiAst Prefix()
    {
        var token = Current;
        switch (token.Kind)
        {
            case OpenUiTokenKind.String:
                _pos++;
                return OpenUiAst.Str(token.Text);
            case OpenUiTokenKind.Number:
                _pos++;
                return OpenUiAst.Num(token.Number);
            case OpenUiTokenKind.True:
                _pos++;
                return OpenUiAst.Bool(true);
            case OpenUiTokenKind.False:
                _pos++;
                return OpenUiAst.Bool(false);
            case OpenUiTokenKind.Null:
                _pos++;
                return OpenUiAst.NullLiteral;
            case OpenUiTokenKind.LBracket:
                return ArrayLiteral();
            case OpenUiTokenKind.LBrace:
                return ObjectLiteral();
            case OpenUiTokenKind.StateName:
                _pos++;
                if (Current.Kind == OpenUiTokenKind.Equals)
                {
                    _pos++;
                    return new OpenUiAst(OpenUiAstKind.Assign) { Name = token.Text, Left = Expression(0) };
                }
                return OpenUiAst.State(token.Text);
            case OpenUiTokenKind.TypeName:
                // Built-ins need their @; only Action works with or without it. Count(x) is the reference Count.
                if (PeekNext.Kind == OpenUiTokenKind.LParen && (!OpenUiBuiltins.IsBuiltinCall(token.Text) || token.Text == OpenUiBuiltins.ActionCall))
                {
                    return Call();
                }
                _pos++;
                return OpenUiAst.Ref(token.Text);
            case OpenUiTokenKind.AtName:
                if (PeekNext.Kind == OpenUiTokenKind.LParen)
                {
                    var call = Call();
                    return OpenUiBuiltins.IsBuiltinCall(call.Name) ? call : call with { IsFunction = true };
                }
                _pos++;
                return OpenUiAst.Ref(token.Text);
            case OpenUiTokenKind.Identifier:
                _pos++;
                return OpenUiAst.Ref(token.Text);
            case OpenUiTokenKind.Not:
            case OpenUiTokenKind.Minus:
                _pos++;
                return new OpenUiAst(OpenUiAstKind.Unary) { Name = token.Kind == OpenUiTokenKind.Not ? "!" : "-", Left = Expression(PrecUnary) };
            case OpenUiTokenKind.LParen:
                _pos++;
                var inner = Expression(0);
                Eat(OpenUiTokenKind.RParen);
                return inner;
            default:
                _pos++; // an unexpected token reads as null
                return OpenUiAst.NullLiteral;
        }
    }

    private OpenUiAst Infix(OpenUiAst left)
    {
        var token = Advance();
        switch (token.Kind)
        {
            case OpenUiTokenKind.Question:
                var then = Expression(0);
                Eat(OpenUiTokenKind.Colon);
                var otherwise = Expression(0);
                return new OpenUiAst(OpenUiAstKind.Ternary) { Left = left, Right = then, Other = otherwise };
            case OpenUiTokenKind.Dot:
                var field = Current;
                _pos++;
                string name = field.Kind switch
                {
                    OpenUiTokenKind.Identifier or OpenUiTokenKind.TypeName or OpenUiTokenKind.String => field.Text,
                    OpenUiTokenKind.Number => OpenUiCoercion.NumberToString(field.Number),
                    OpenUiTokenKind.StateName => field.Text[1..],
                    _ => "?",
                };
                return new OpenUiAst(OpenUiAstKind.Member) { Left = left, Name = name };
            case OpenUiTokenKind.LBracket:
                var index = Expression(0);
                Eat(OpenUiTokenKind.RBracket);
                return new OpenUiAst(OpenUiAstKind.Index) { Left = left, Right = index };
        }
        var (op, precedence) = token.Kind switch
        {
            OpenUiTokenKind.Plus => ("+", PrecAdd),
            OpenUiTokenKind.Minus => ("-", PrecAdd),
            OpenUiTokenKind.Star => ("*", PrecMultiply),
            OpenUiTokenKind.Slash => ("/", PrecMultiply),
            OpenUiTokenKind.Percent => ("%", PrecMultiply),
            OpenUiTokenKind.EqualEqual => ("==", PrecEquality),
            OpenUiTokenKind.NotEqual => ("!=", PrecEquality),
            OpenUiTokenKind.Greater => (">", PrecCompare),
            OpenUiTokenKind.Less => ("<", PrecCompare),
            OpenUiTokenKind.GreaterEqual => (">=", PrecCompare),
            OpenUiTokenKind.LessEqual => ("<=", PrecCompare),
            OpenUiTokenKind.And => ("&&", PrecAnd),
            _ => ("||", PrecOr),
        };
        return new OpenUiAst(OpenUiAstKind.Binary) { Name = op, Left = left, Right = Expression(precedence) };
    }

    /// `Name(arg arg ...)`: commas are optional.
    private OpenUiAst Call()
    {
        string name = Advance().Text;
        Eat(OpenUiTokenKind.LParen);
        var args = new List<OpenUiAst>();
        while (Current.Kind is not (OpenUiTokenKind.RParen or OpenUiTokenKind.End))
        {
            args.Add(Expression(0));
            if (Current.Kind == OpenUiTokenKind.Comma) _pos++;
        }
        Eat(OpenUiTokenKind.RParen);
        return OpenUiAst.Call(name, args);
    }

    private OpenUiAst ArrayLiteral()
    {
        _pos++;
        var items = new List<OpenUiAst>();
        while (Current.Kind is not (OpenUiTokenKind.RBracket or OpenUiTokenKind.End))
        {
            items.Add(Expression(0));
            if (Current.Kind == OpenUiTokenKind.Comma) _pos++;
        }
        Eat(OpenUiTokenKind.RBracket);
        return new OpenUiAst(OpenUiAstKind.Array) { Items = items };
    }

    /// `{ key: value ... }`: keys are names, strings, numbers, component names or $names (the $ dropped); any other
    /// token is the key "?".
    private OpenUiAst ObjectLiteral()
    {
        _pos++;
        var entries = new List<KeyValuePair<string, OpenUiAst>>();
        while (Current.Kind is not (OpenUiTokenKind.RBrace or OpenUiTokenKind.End))
        {
            var key = Advance();
            string name = key.Kind switch
            {
                OpenUiTokenKind.Identifier or OpenUiTokenKind.TypeName or OpenUiTokenKind.String => key.Text,
                OpenUiTokenKind.Number => OpenUiCoercion.NumberToString(key.Number),
                OpenUiTokenKind.StateName => key.Text[1..],
                _ => "?",
            };
            Eat(OpenUiTokenKind.Colon);
            entries.Add(new(name, Expression(0)));
            if (Current.Kind == OpenUiTokenKind.Comma) _pos++;
        }
        Eat(OpenUiTokenKind.RBrace);
        return new OpenUiAst(OpenUiAstKind.Object) { Entries = entries };
    }
}
