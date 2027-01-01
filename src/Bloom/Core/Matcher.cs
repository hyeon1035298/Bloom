using System;
using System.Collections.Generic;
using System.Text;

namespace Bloom.Core;

/// What a candidate is matched on, computed once per indexed item.
internal sealed class MatchTarget
{
    public readonly string Lower, Compact, Initials, Chosung, Keys;
    public readonly string[] Words;
    public readonly MatchTarget[]? Aliases;

    /// A thing named in both languages: found by the name it shows first, then by its other names and its keywords.
    public static MatchTarget Named(string ko, string en, string words) =>
        new(Tr(ko, en), Code switch { "ko" => new[] { en, words }, "en" => new[] { ko, words }, _ => new[] { ko, en, words } });

    public MatchTarget(string title, IEnumerable<string>? aliases = null)
    {
        Lower = title.ToLowerInvariant().Trim();
        Compact = Lower.Replace(" ", "");
        Words = SplitWords(title);
        var ini = new StringBuilder();
        foreach (string w in Words)
            if (w.Length > 0) ini.Append(w[0]);
        Initials = ini.ToString();
        Chosung = Hangul.HasHangul(Lower) ? Hangul.Chosung(Lower) : "";
        Keys = Chosung.Length == 0 ? Compact : Hangul.Keys(Lower);
        if (aliases is not null)
        {
            var list = new List<MatchTarget>();
            foreach (string a in aliases)
                if (!string.IsNullOrWhiteSpace(a)) list.Add(new MatchTarget(a, null));
            if (list.Count > 0) Aliases = list.ToArray();
        }
    }

    /// Words split on spaces, punctuation and camelCase ("VisualStudioCode" → visual studio code).
    private static string[] SplitWords(string s)
    {
        var words = new List<string>();
        var cur = new StringBuilder();
        char prev = '\0';
        foreach (char c in s)
        {
            bool sep = char.IsWhiteSpace(c) || c is '-' or '_' or '.' or '(' or ')' or '[' or ']' or '/' or '\\' or ':' or ',' or '+' or '&';
            bool camel = char.IsUpper(c) && char.IsLower(prev);
            if (sep || camel)
            {
                if (cur.Length > 0) words.Add(cur.ToString().ToLowerInvariant());
                cur.Clear();
                if (sep)
                {
                    prev = c;
                    continue;
                }
            }
            cur.Append(c);
            prev = c;
        }
        if (cur.Length > 0) words.Add(cur.ToString().ToLowerInvariant());
        return words.ToArray();
    }
}

internal sealed class Query
{
    public readonly string Raw, Lower, Compact, Keys;
    public readonly bool Chosung, HasHangul;

    public Query(string raw)
    {
        Raw = raw;
        Lower = raw.Trim().ToLowerInvariant();
        Compact = Lower.Replace(" ", "");
        HasHangul = Hangul.HasHangul(Lower);
        Chosung = Hangul.IsChosungQuery(Lower);
        Keys = HasHangul ? Hangul.Keys(Lower) : Compact;
    }

    public bool IsEmpty => Lower.Length == 0;

    /// One letter alone: standing inside a word it is chance ("색" is in 검색).
    public bool OneLetter => Compact.Length < 2;

    private Query[]? parts;

    /// The words typed, each a query of its own; empty where there is only one.
    public IReadOnlyList<Query> Parts => parts ??= Lower.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } words ? Array.ConvertAll(words, w => new Query(w)) : [];
}

internal static class Matcher
{
    /// Scores from here up matched at a start: of the text, of one of its words, its initials or chosung, or its keys
    /// typed in the other input mode. Below: inside a word, or loosely (fuzzy).
    public const int AtStart = 700;

    /// Scores from here up have what was typed as it stands (an alias's score is 40 lower); below, its letters stand
    /// apart in it, or its keys inside a word.
    public const int AsTyped = 560;

    /// 0 = no match; otherwise roughly 300…1000 (higher is better).
    public static int Score(Query q, MatchTarget t)
    {
        if (q.IsEmpty) return 0;
        int best = Core(q, t);
        if (t.Aliases is not null)
            foreach (var a in t.Aliases)
                best = Math.Max(best, Core(q, a) - 40);
        return best;
    }

    /// Whether `t` itself, its aliases left out, matches at a start (AtStart).
    public static bool Begins(Query q, MatchTarget t) => !q.IsEmpty && Core(q, t) >= AtStart;

    /// A name used just once (an Everything reply). A literal prefix needs no word, initial or key index.
    public static int ScoreName(Query q, ReadOnlySpan<char> name)
    {
        if (q.IsEmpty) return 0;
        name = name.Trim();
        if (name.StartsWith(q.Lower, StringComparison.Ordinal)) return PrefixScore(q.Lower.Length, name.Length);
        return Score(q, new MatchTarget(name.ToString()));
    }

    private static int Coverage(int typed, int length) => Math.Min(60, typed * 60 / length);

    private static int PrefixScore(int typed, int length) => typed == length ? 1000 : 900 + Coverage(typed, length);

    private static int Core(Query q, MatchTarget t)
    {
        string s = t.Lower, qs = q.Lower;
        if (s.Length == 0) return 0;
        if (s[0] == qs[0] && s.StartsWith(qs, StringComparison.Ordinal)) return PrefixScore(qs.Length, s.Length);
        // Even a fuzzy match needs the first letter and room for every letter. The keys in the other input
        // mode can still fit, and initial consonants need not occur as literal letters in the name.
        if (q.Compact.Length > t.Compact.Length || (q.HasHangul && t.Chosung.Length == 0) || (!q.Chosung && !s.Contains(qs[0])))
            return KeyScore(q, t);
        if (t.Compact == q.Compact) return 1000;
        int coverage = Coverage(qs.Length, s.Length);
        if (t.Compact.StartsWith(q.Compact, StringComparison.Ordinal)) return 880 + coverage;
        foreach (string w in t.Words)
            if (w.StartsWith(qs, StringComparison.Ordinal))
                return 800 + coverage;
        if (q.Compact.Length >= 2 && t.Initials.StartsWith(q.Compact, StringComparison.Ordinal)) return 770 + coverage / 2;
        if (q.Chosung && t.Chosung.Length > 0)
        {
            if (t.Chosung.StartsWith(q.Compact, StringComparison.Ordinal)) return 760 + coverage / 2;
            if (q.Compact.Length >= 2 && t.Chosung.Contains(q.Compact, StringComparison.Ordinal)) return 620;
        }
        int at = s.IndexOf(qs, StringComparison.Ordinal);
        if (at >= 0) return 660 - Math.Min(at, 60);
        int keys = KeyScore(q, t);
        if (keys != 0) return keys;
        if (q.Compact.Length >= 2) return Fuzzy(q.Compact, t.Compact);
        return 0;
    }

    /// The same keys in the other input mode, or a syllable still being composed.
    private static int KeyScore(Query q, MatchTarget t)
    {
        if (q.Keys.Length < 2 || q.Keys.Length > t.Keys.Length || (!q.HasHangul && (q.Keys.Length < 3 || t.Chosung.Length == 0))) return 0;
        int k = t.Keys.IndexOf(q.Keys, StringComparison.Ordinal);
        if (k == 0) return 720 + Coverage(q.Lower.Length, t.Lower.Length) / 2;
        return k > 0 && q.Keys.Length >= 3 ? 560 - Math.Min(k, 60) : 0;
    }

    /// In-order subsequence with bonuses for runs and word starts; 0 if not all chars appear.
    private static int Fuzzy(string q, string s)
    {
        int si = 0, run = 0, score = 0, gaps = 0, first = -1;
        for (int qi = 0; qi < q.Length; qi++)
        {
            int found = s.IndexOf(q[qi], si);
            if (found < 0) return 0;
            if (first < 0) first = found;
            if (found == si && qi > 0)
            {
                run++;
                score += 12 + run * 4;
            }
            else
            {
                run = 0;
                gaps += found - si;
                if (found == 0 || !char.IsLetterOrDigit(s[found - 1])) score += 10;
            }
            si = found + 1;
        }
        int total = 330 + score - Math.Min(gaps * 3, 120) - Math.Min(first * 2, 40);
        return Math.Clamp(total, 300, 540);
    }
}
