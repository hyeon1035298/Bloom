using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Bloom.Board.OpenUi;

/// The `pattern` validation rule's regular expressions (spec/language.md, section 5.4): the subset common to
/// ECMAScript and ICU, read by code point, with a static safety check and a translation to a .NET pattern. A pattern
/// is parsed into a small tree; the tree is refused when it is too long, repeats a repetition, repeats an
/// alternation whose branches can start alike, or puts two unbounded repetitions over shared characters next to
/// each other. The translation spells every class as explicit code point ranges (astral ones as UTF-16 pairs), so
/// .NET's own class and anchor meanings never come into play, and every match runs under MatchTimeoutMs.
/// The same checks guard A2UI's regex function; the cores keep separate copies so either can change alone.
internal static class OpenUiRegexGuard
{
    /// Code points of a value a pattern is tested against; a longer value fails the rule.
    private const int MaxValueLength = 4096;

    /// The largest bound a `{n,m}` quantifier may give.
    private const int MaxRepeat = 65535;

    /// Time one match may take; a match that runs longer fails the rule.
    private const int MatchTimeoutMs = 50;

    private const int MaxCodePoint = 0x10FFFF;
    private const int SurrogateStart = 0xD800;
    private const int SurrogateEnd = 0xDFFF;
    private const int LowSurrogateStart = 0xDC00;
    private const int BmpEnd = 0xFFFF;

    private static readonly Span[] Digit = [new(0x30, 0x39)];
    private static readonly Span[] Word = [new(0x30, 0x39), new(0x41, 0x5A), new(0x5F, 0x5F), new(0x61, 0x7A)];
    private static readonly Span[] Space =
    [
        new(0x09, 0x0D), new(0x20, 0x20), new(0xA0, 0xA0), new(0x1680, 0x1680), new(0x2000, 0x200A),
        new(0x2028, 0x2029), new(0x202F, 0x202F), new(0x205F, 0x205F), new(0x3000, 0x3000), new(0xFEFF, 0xFEFF),
    ];
    private static readonly Span[] LineTerminators = [new(0x0A, 0x0A), new(0x0D, 0x0D), new(0x2028, 0x2029)];
    private const string SyntaxChars = "^$\\.*+?()[]{}|/";

    private const string WordChar = "[A-Za-z0-9_]";
    private const string WordBoundary = "(?:(?<=" + WordChar + ")(?!" + WordChar + ")|(?<!" + WordChar + ")(?=" + WordChar + "))";
    private const string NotWordBoundary = "(?:(?<=" + WordChar + ")(?=" + WordChar + ")|(?<!" + WordChar + ")(?!" + WordChar + "))";

    /// Why a pattern is refused (UNSUPPORTED_SYNTAX, PATTERN_TOO_LONG, NESTED_QUANTIFIER, OVERLAPPING_ALTERNATION,
    /// ADJACENT_OVERLAP), or null when it is accepted.
    public static string? Rejection(string pattern) => Analyze(pattern, out _);

    /// The .NET regex for an accepted pattern, or null for a refused one.
    public static Regex? Compile(string pattern)
    {
        if (Analyze(pattern, out var tree) is not null || tree is null) return null;
        try
        {
            return new Regex(Translate(tree), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(MatchTimeoutMs));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// Whether the value contains a match. Null when the pattern is refused; false when the value is longer than
    /// MaxValueLength code points or the match ran past its time limit.
    public static bool? Test(string pattern, string value)
    {
        if (Compile(pattern) is not { } regex) return null;
        if (CountCodePoints(value) > MaxValueLength) return false;
        try
        {
            return regex.IsMatch(value);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    public static int CountCodePoints(string text)
    {
        int count = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
            count++;
        }
        return count;
    }

    private static string? Analyze(string pattern, out Node? tree)
    {
        tree = null;
        if (CountCodePoints(pattern) > OpenUiLimits.MaxPatternLength) return "PATTERN_TOO_LONG";
        try
        {
            tree = new Parser(ToCodePoints(pattern)).ParseAll();
        }
        catch (SyntaxError)
        {
            return "UNSUPPORTED_SYNTAX";
        }
        if (HasNestedQuantifier(tree)) return "NESTED_QUANTIFIER";
        if (HasOverlappingAlternation(tree)) return "OVERLAPPING_ALTERNATION";
        if (HasAdjacentOverlap(tree)) return "ADJACENT_OVERLAP";
        return null;
    }

    private static int[] ToCodePoints(string pattern)
    {
        var points = new List<int>(pattern.Length);
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= pattern.Length || !char.IsLowSurrogate(pattern[i + 1])) throw new SyntaxError("Lone high surrogate in pattern");
                points.Add(char.ConvertToUtf32(c, pattern[i + 1]));
                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                throw new SyntaxError("Lone low surrogate in pattern");
            }
            else
            {
                points.Add(c);
            }
        }
        return points.ToArray();
    }

    // Code point ranges

    private readonly record struct Span(int Start, int End);

    private static IEnumerable<Span> WithoutSurrogates(Span span)
    {
        if (span.Start > span.End) yield break;
        if (span.End < SurrogateStart || span.Start > SurrogateEnd)
        {
            yield return span;
            yield break;
        }
        if (span.Start < SurrogateStart) yield return new Span(span.Start, SurrogateStart - 1);
        if (span.End > SurrogateEnd) yield return new Span(SurrogateEnd + 1, span.End);
    }

    /// Sorted, merged ranges without the surrogate block.
    private static Span[] Normalize(IEnumerable<Span> spans)
    {
        var split = spans.SelectMany(WithoutSurrogates).OrderBy(s => s.Start).ThenBy(s => s.End).ToList();
        var merged = new List<Span>();
        foreach (var span in split)
        {
            if (merged.Count > 0 && span.Start <= merged[^1].End + 1)
            {
                merged[^1] = new Span(merged[^1].Start, Math.Max(merged[^1].End, span.End));
            }
            else
            {
                merged.Add(span);
            }
        }
        return merged.ToArray();
    }

    private static Span[] Complement(IEnumerable<Span> spans)
    {
        var result = new List<Span>();
        int cursor = 0;
        foreach (var span in Normalize(spans))
        {
            if (span.Start > cursor) result.AddRange(WithoutSurrogates(new Span(cursor, span.Start - 1)));
            cursor = span.End + 1;
        }
        if (cursor <= MaxCodePoint) result.AddRange(WithoutSurrogates(new Span(cursor, MaxCodePoint)));
        return Normalize(result);
    }

    private static bool Overlap(Span[] a, Span[] b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i].End < b[j].Start) i++;
            else if (b[j].End < a[i].Start) j++;
            else return true;
        }
        return false;
    }

    // Tree

    private abstract record Node;
    private sealed record EmptyNode : Node;
    private sealed record CharSetNode(Span[] Ranges) : Node;
    private sealed record GroupNode(bool Capturing, Node Child) : Node;
    private sealed record LookaheadNode(bool Negated, Node Child) : Node;
    private sealed record AnchorNode(string Translation) : Node;
    private sealed record ConcatNode(Node[] Items) : Node;
    private sealed record AltNode(Node[] Branches) : Node;
    private sealed record RepeatNode(Node Child, int Min, int? Max, bool Lazy) : Node;

    private sealed class SyntaxError(string message) : Exception(message);

    private sealed class Parser(int[] points)
    {
        private int _pos;

        private bool Eof => _pos >= points.Length;

        private int Peek(int offset = 0) => _pos + offset < points.Length ? points[_pos + offset] : -1;

        private int Next() => !Eof ? points[_pos++] : throw new SyntaxError("Unexpected end of pattern");

        private bool Eat(int c)
        {
            if (Peek() != c) return false;
            _pos++;
            return true;
        }

        public Node ParseAll()
        {
            var tree = Disjunction();
            if (!Eof) throw new SyntaxError("Unmatched closing parenthesis");
            return tree;
        }

        private Node Disjunction()
        {
            var branches = new List<Node> { Alternative() };
            while (Eat('|')) branches.Add(Alternative());
            return branches.Count == 1 ? branches[0] : new AltNode(branches.ToArray());
        }

        private Node Alternative()
        {
            var items = new List<Node>();
            while (!Eof && Peek() != '|' && Peek() != ')') items.Add(Term());
            return items.Count switch
            {
                0 => new EmptyNode(),
                1 => items[0],
                _ => new ConcatNode(items.ToArray()),
            };
        }

        private static bool IsQuantifierStart(int c) => c is '*' or '+' or '?' or '{';

        private Node Term()
        {
            var atom = Atom();
            if (!IsQuantifierStart(Peek())) return atom;
            if (atom is AnchorNode or LookaheadNode) throw new SyntaxError("Quantifier on an assertion is not supported");
            int q = Next();
            int min;
            int? max;
            switch (q)
            {
                case '*': min = 0; max = null; break;
                case '+': min = 1; max = null; break;
                case '?': min = 0; max = 1; break;
                default: (min, max) = BracedBounds(); break;
            }
            bool lazy = Eat('?');
            if (IsQuantifierStart(Peek())) throw new SyntaxError("Possessive or chained quantifiers are not supported");
            return new RepeatNode(atom, min, max, lazy);
        }

        private int? Decimal()
        {
            if (Peek() < '0' || Peek() > '9') return null;
            long value = 0;
            while (Peek() >= '0' && Peek() <= '9')
            {
                value = Math.Min(value * 10 + (Next() - '0'), int.MaxValue);
            }
            return (int)value;
        }

        private (int, int?) BracedBounds()
        {
            int min = Decimal() ?? throw new SyntaxError("Malformed brace quantifier");
            if (min > MaxRepeat) throw new SyntaxError("Quantifier lower bound is too large");
            if (Eat('}')) return (min, min);
            if (!Eat(',')) throw new SyntaxError("Malformed brace quantifier");
            if (Eat('}')) return (min, null);
            int? max = Decimal();
            if (max is null || !Eat('}')) throw new SyntaxError("Malformed brace quantifier");
            if (max > MaxRepeat) throw new SyntaxError("Quantifier upper bound is too large");
            if (max < min) throw new SyntaxError("Quantifier minimum exceeds maximum");
            return (min, max);
        }

        private Node Atom()
        {
            int c = Next();
            switch (c)
            {
                case '^': return new AnchorNode("\\A");
                case '$': return new AnchorNode("\\z");
                case '.': return new CharSetNode(Complement(LineTerminators));
                case '[': return Class();
                case '(': return Group();
                case '\\':
                    var escape = Escape(false);
                    if (escape.Anchor is not null) return new AnchorNode(escape.Anchor);
                    return new CharSetNode(escape.Ranges ?? [new Span(escape.Single, escape.Single)]);
                case '{':
                case '}':
                case ']':
                    throw new SyntaxError("Unescaped brace or bracket is not supported");
                case '*':
                case '+':
                case '?':
                    throw new SyntaxError("Nothing to repeat");
                default:
                    return new CharSetNode([new Span(c, c)]);
            }
        }

        private Node Group()
        {
            if (!Eat('?'))
            {
                var body = Disjunction();
                if (!Eat(')')) throw new SyntaxError("Unclosed group");
                return new GroupNode(true, body);
            }
            int modifier = Peek();
            if (modifier != ':' && modifier != '=' && modifier != '!') throw new SyntaxError("Unsupported group extension");
            Next();
            var inner = Disjunction();
            if (!Eat(')')) throw new SyntaxError("Unclosed group");
            return modifier == ':' ? new GroupNode(false, inner) : new LookaheadNode(modifier == '!', inner);
        }

        private Node Class()
        {
            bool negated = Eat('^');
            var ranges = new List<Span>();
            while (!Eof && Peek() != ']') ranges.AddRange(ClassItem());
            if (!Eat(']')) throw new SyntaxError("Unclosed character class");
            if (ranges.Count == 0) throw new SyntaxError("Empty character class");
            var normal = Normalize(ranges);
            return new CharSetNode(negated ? Complement(normal) : normal);
        }

        private Span[] ClassItem()
        {
            var (first, firstRanges) = ClassAtom();
            if (Peek() != '-' || Peek(1) == ']') return firstRanges;
            Next();
            if (Peek() == '-') throw new SyntaxError("Character class subtraction is not supported");
            var (second, _) = ClassAtom();
            if (first is null || second is null) throw new SyntaxError("Character class escape cannot form a range");
            if (first > second) throw new SyntaxError("Character class range out of order");
            return [new Span(first.Value, second.Value)];
        }

        private (int?, Span[]) ClassAtom()
        {
            int c = Peek();
            if (c == '\\')
            {
                Next();
                var escape = Escape(true);
                return escape.Ranges is null ? (escape.Single, [new Span(escape.Single, escape.Single)]) : (null, escape.Ranges);
            }
            if (c == '[') throw new SyntaxError("Nested character class is not supported");
            if (c == '&' && Peek(1) == '&') throw new SyntaxError("Character class intersection is not supported");
            int literal = Next();
            return (literal, [new Span(literal, literal)]);
        }

        private readonly record struct EscapeResult(int Single, Span[]? Ranges, string? Anchor);

        private EscapeResult Escape(bool inClass)
        {
            if (Eof) throw new SyntaxError("Trailing backslash in pattern");
            int c = Next();
            switch (c)
            {
                case 'b': return inClass ? new EscapeResult(0x08, null, null) : new EscapeResult(0, null, WordBoundary);
                case 'B':
                    if (inClass) throw new SyntaxError("A not-word-boundary escape is not supported inside a character class");
                    return new EscapeResult(0, null, NotWordBoundary);
                case 'd': return new EscapeResult(0, Digit, null);
                case 'D': return new EscapeResult(0, Complement(Digit), null);
                case 'w': return new EscapeResult(0, Word, null);
                case 'W': return new EscapeResult(0, Complement(Word), null);
                case 's': return new EscapeResult(0, Normalize(Space), null);
                case 'S': return new EscapeResult(0, Complement(Space), null);
                case 't': return new EscapeResult(0x09, null, null);
                case 'n': return new EscapeResult(0x0A, null, null);
                case 'v': return new EscapeResult(0x0B, null, null);
                case 'f': return new EscapeResult(0x0C, null, null);
                case 'r': return new EscapeResult(0x0D, null, null);
                case '0':
                    if (Peek() >= '0' && Peek() <= '9') throw new SyntaxError("Octal escape is not supported");
                    return new EscapeResult(0, null, null);
                case >= '1' and <= '9':
                    throw new SyntaxError("Backreference or octal escape is not supported");
                case 'x': return new EscapeResult(FixedHex(2), null, null);
                case 'u': return new EscapeResult(Eat('{') ? BracedHex() : NotSurrogate(FixedHex(4)), null, null);
            }
            if (SyntaxChars.Contains((char)c, StringComparison.Ordinal) || (inClass && c == '-')) return new EscapeResult(c, null, null);
            throw new SyntaxError("Unsupported escape sequence");
        }

        private static int HexValue(int c) => c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'A' and <= 'F' => c - 'A' + 10,
            >= 'a' and <= 'f' => c - 'a' + 10,
            _ => -1,
        };

        private int FixedHex(int digits)
        {
            int value = 0;
            for (int i = 0; i < digits; i++)
            {
                int h = HexValue(Peek());
                if (h < 0) throw new SyntaxError("Invalid hexadecimal escape");
                Next();
                value = (value << 4) | h;
            }
            return value;
        }

        private int BracedHex()
        {
            int value = 0, count = 0;
            while (!Eof && Peek() != '}')
            {
                int h = HexValue(Peek());
                if (h < 0) throw new SyntaxError("Invalid braced Unicode escape");
                Next();
                value = value * 16 + h;
                count++;
                if (value > MaxCodePoint) throw new SyntaxError("Unicode escape exceeds the last code point");
            }
            if (count == 0 || !Eat('}')) throw new SyntaxError("Malformed braced Unicode escape");
            return NotSurrogate(value);
        }

        private static int NotSurrogate(int c) =>
            c is >= SurrogateStart and <= SurrogateEnd ? throw new SyntaxError("Surrogate code point escape is not supported") : c;
    }

    // Safety analysis

    private static Node Unwrap(Node node)
    {
        while (node is GroupNode group) node = group.Child;
        return node;
    }

    private static Node[] ChildrenOf(Node node) => node switch
    {
        GroupNode g => [g.Child],
        LookaheadNode l => [l.Child],
        RepeatNode r => [r.Child],
        ConcatNode c => c.Items,
        AltNode a => a.Branches,
        _ => [],
    };

    private static bool Nullable(Node node) => node switch
    {
        EmptyNode or AnchorNode or LookaheadNode => true,
        CharSetNode => false,
        RepeatNode r when r.Min == 0 => true,
        AltNode a => a.Branches.Any(Nullable),
        _ => ChildrenOf(node).All(Nullable),
    };

    private static Span[] First(Node node)
    {
        switch (node)
        {
            case CharSetNode c:
                return c.Ranges;
            case GroupNode g:
                return First(g.Child);
            case RepeatNode r:
                return r.Max == 0 ? [] : First(r.Child);
            case AltNode a:
                return Normalize(a.Branches.SelectMany(First).ToList());
            case ConcatNode c:
                var acc = new List<Span>();
                foreach (var item in c.Items)
                {
                    acc.AddRange(First(item));
                    if (!Nullable(item)) break;
                }
                return Normalize(acc);
            default:
                return [];
        }
    }

    /// Every character the node can consume, lookaheads left out.
    private static Span[] Chars(Node node)
    {
        if (node is CharSetNode set) return set.Ranges;
        Node[] children = node switch
        {
            GroupNode g => [g.Child],
            RepeatNode r => r.Max == 0 ? [] : [r.Child],
            ConcatNode c => c.Items,
            AltNode a => a.Branches,
            _ => [],
        };
        return children.Length == 0 ? [] : Normalize(children.SelectMany(Chars).ToList());
    }

    private static bool HasUnbounded(Node node) => (node is RepeatNode { Max: null }) || ChildrenOf(node).Any(HasUnbounded);

    private static bool HasNestedQuantifier(Node node)
    {
        if (node is RepeatNode r && (r.Max is null || r.Max > 1) && HasUnbounded(r.Child)) return true;
        return ChildrenOf(node).Any(HasNestedQuantifier);
    }

    private static bool HasOverlappingAlternation(Node node)
    {
        if (node is RepeatNode { Max: null } r && Unwrap(r.Child) is AltNode alt)
        {
            var firsts = alt.Branches.Select(b => First(Unwrap(b))).ToArray();
            for (int i = 0; i < firsts.Length; i++)
            {
                for (int j = i + 1; j < firsts.Length; j++)
                {
                    if (Overlap(firsts[i], firsts[j])) return true;
                }
            }
        }
        return ChildrenOf(node).Any(HasOverlappingAlternation);
    }

    private static bool HasAdjacentOverlap(Node node)
    {
        if (node is ConcatNode concat)
        {
            for (int i = 0; i < concat.Items.Length; i++)
            {
                if (Unwrap(concat.Items[i]) is not RepeatNode { Max: null } x) continue;
                var xChars = Chars(x.Child);
                for (int k = i + 1; k < concat.Items.Length; k++)
                {
                    var item = concat.Items[k];
                    if (Unwrap(item) is RepeatNode { Max: null } y && Overlap(xChars, Chars(y.Child))) return true;
                    if (!Nullable(item)) break;
                }
            }
        }
        return ChildrenOf(node).Any(HasAdjacentOverlap);
    }

    // Translation

    private static string Translate(Node node)
    {
        switch (node)
        {
            case EmptyNode:
                return "";
            case AnchorNode a:
                return a.Translation;
            case CharSetNode c:
                return CharSet(c.Ranges);
            case GroupNode g:
                return (g.Capturing ? "(" : "(?:") + Translate(g.Child) + ")";
            case LookaheadNode l:
                return (l.Negated ? "(?!" : "(?=") + Translate(l.Child) + ")";
            case ConcatNode c:
                return string.Concat(c.Items.Select(Translate));
            case AltNode a:
                return string.Join("|", a.Branches.Select(Translate));
            default:
                var r = (RepeatNode)node;
                string child = Translate(r.Child);
                // A set is one class unless it holds astral ranges, which come out as an alternation.
                bool atom = r.Child is GroupNode || (r.Child is CharSetNode && child.StartsWith('['));
                return (atom ? child : "(?:" + child + ")") + Quantifier(r.Min, r.Max, r.Lazy);
        }
    }

    private static string Quantifier(int min, int? max, bool lazy)
    {
        string q = (min, max) switch
        {
            (0, null) => "*",
            (1, null) => "+",
            (0, 1) => "?",
            (_, null) => "{" + min.ToString(CultureInfo.InvariantCulture) + ",}",
            _ when min == max => "{" + min.ToString(CultureInfo.InvariantCulture) + "}",
            _ => "{" + min.ToString(CultureInfo.InvariantCulture) + "," + max!.Value.ToString(CultureInfo.InvariantCulture) + "}",
        };
        return lazy ? q + "?" : q;
    }

    /// One UTF-16 unit as a .NET pattern escape: a backslash, `u` and four hex digits.
    private static string Unit(int c) => "\\" + "u" + c.ToString("X4", CultureInfo.InvariantCulture);

    /// A code point set as .NET pattern text: the BMP part as one class, astral ranges as high-surrogate/low-surrogate
    /// pairs; an empty set never matches.
    private static string CharSet(Span[] ranges)
    {
        var bmp = new StringBuilder();
        var astral = new List<string>();
        foreach (var span in ranges)
        {
            if (span.Start <= BmpEnd)
            {
                int end = Math.Min(span.End, BmpEnd);
                bmp.Append(Unit(span.Start));
                if (end != span.Start) bmp.Append('-').Append(Unit(end));
            }
            if (span.End > BmpEnd) AddAstral(astral, Math.Max(span.Start, BmpEnd + 1), span.End);
        }
        if (bmp.Length == 0 && astral.Count == 0) return "[^" + Unit(0) + "-" + Unit(BmpEnd) + "]";
        var parts = new List<string>();
        if (bmp.Length > 0) parts.Add("[" + bmp + "]");
        parts.AddRange(astral);
        return parts.Count == 1 ? parts[0] : "(?:" + string.Join("|", parts) + ")";
    }

    private static void AddAstral(List<string> parts, int start, int end)
    {
        string s = char.ConvertFromUtf32(start);
        string e = char.ConvertFromUtf32(end);
        int hs = s[0], ls = s[1], he = e[0], le = e[1];
        if (hs == he)
        {
            parts.Add(Unit(hs) + "[" + Unit(ls) + "-" + Unit(le) + "]");
            return;
        }
        parts.Add(Unit(hs) + "[" + Unit(ls) + "-" + Unit(SurrogateEnd) + "]");
        if (he - hs > 1) parts.Add("[" + Unit(hs + 1) + "-" + Unit(he - 1) + "][" + Unit(LowSurrogateStart) + "-" + Unit(SurrogateEnd) + "]");
        parts.Add(Unit(he) + "[" + Unit(LowSurrogateStart) + "-" + Unit(le) + "]");
    }
}
