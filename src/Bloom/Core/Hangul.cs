using System;
using System.Buffers;
using System.Linq;
using System.Text;

namespace Bloom.Core;

/// Hangul helpers for search: 초성 strings ("메모장" → "ㅁㅁㅈ"), and the 2-beolsik key string
/// ("메모장" → "apahwkd", "초개ㅡㄷ" → "chrome"), which makes a query typed in the wrong input mode,
/// or still mid-composition ("멤" while typing 메모), match the same way as the intended text.
internal static class Hangul
{
    private const string Cho = "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ";

    private static readonly string[] ChoKeys = { "r", "R", "s", "e", "E", "f", "a", "q", "Q", "t", "T", "d", "w", "W", "c", "z", "x", "v", "g" };

    private static readonly string[] JungKeys =
    {
        "k", "o", "i", "O", "j", "p", "u", "P", "h", "hk", "ho", "hl", "y", "n", "nj", "np", "nl", "b", "m", "ml", "l",
    };

    private static readonly string[] JongKeys =
    {
        "", "r", "R", "rt", "s", "sw", "sg", "e", "f", "fr", "fa", "fq", "ft", "fx", "fv", "fg", "a", "q", "qt", "t", "T", "d", "w", "c", "z", "x", "v", "g",
    };

    // compatibility jamo (U+3131…U+3163) → keys
    private static readonly string[] CompatKeys =
    {
        "r", "R", "rt", "s", "sw", "sg", "e", "E", "f", "fr", "fa", "fq", "ft", "fx", "fv", "fg", "a", "q", "Q", "qt", "t", "T", "d", "w", "W", "c", "z", "x", "v", "g", // ㄱ…ㅎ
        "k", "o", "i", "O", "j", "p", "u", "P", "h", "hk", "ho", "hl", "y", "n", "nj", "np", "nl", "b", "m", "ml", "l", // ㅏ…ㅣ
    };

    public static bool IsSyllable(char c) => c >= '가' && c <= '힣';

    public static bool IsCompatJamo(char c) => c >= 'ㄱ' && c <= 'ㅣ';

    public static bool IsCompatConsonant(char c) => c >= 'ㄱ' && c <= 'ㅎ';

    public static bool HasHangul(string s)
    {
        foreach (char c in s)
            if (IsSyllable(c) || IsCompatJamo(c))
                return true;
        return false;
    }

    /// True when every non-space char is a consonant jamo (a 초성 query such as "ㅋㅋㅇ").
    public static bool IsChosungQuery(string s)
    {
        bool any = false;
        foreach (char c in s)
        {
            if (c == ' ') continue;
            if (!IsCompatConsonant(c)) return false;
            any = true;
        }
        return any;
    }

    public static string Chosung(string s)
    {
        Span<char> made = s.Length <= Stacked ? stackalloc char[Stacked] : new char[s.Length];
        int n = 0;
        foreach (char c in s)
        {
            if (IsSyllable(c)) made[n++] = Cho[(c - 0xAC00) / 588];
            else if (c != ' ') made[n++] = char.ToLowerInvariant(c);
        }
        return new string(made[..n]);
    }

    /// Up to this many characters a key string is made on the stack (names and typed lines are shorter).
    private const int Stacked = 256;

    /// Printable ASCII but capitals and the space: a string of only these is its own key string (most app, file and
    /// site names, and a query typed in the English mode), given back as it is.
    private static readonly SearchValues<char> PlainKeys =
        SearchValues.Create(Enumerable.Range('!', '~' - '!' + 1).Select(i => (char)i).Where(c => c is < 'A' or > 'Z').ToArray());

    /// Lower-cased 2-beolsik key string; spaces dropped.
    public static string Keys(string s)
    {
        if (!s.AsSpan().ContainsAnyExcept(PlainKeys)) return s;
        int most = s.Length * 5; // a syllable is at most five keys
        char[]? rented = most <= Stacked ? null : ArrayPool<char>.Shared.Rent(most * 2);
        Span<char> both = rented is not null ? rented : stackalloc char[Stacked * 2];
        Span<char> keys = both[..most], lower = both[most..(most * 2)];
        int n = 0;
        foreach (char c in s)
        {
            if (IsSyllable(c))
            {
                int i = c - 0xAC00;
                Put(keys, ref n, ChoKeys[i / 588]);
                Put(keys, ref n, JungKeys[i % 588 / 28]);
                Put(keys, ref n, JongKeys[i % 28]);
            }
            else if (IsCompatJamo(c)) Put(keys, ref n, CompatKeys[c - 0x3131]);
            else if (c != ' ') keys[n++] = c;
        }
        // the whole string lower-cased as string.ToLowerInvariant does (the letters around the Hangul too)
        int made = MemoryExtensions.ToLowerInvariant(keys[..n], lower);
        string result = new(lower[..made]);
        if (rented is not null) ArrayPool<char>.Shared.Return(rented);
        return result;
    }

    /// What the keys of `typed` write in the Korean mode ("qhrhtj" → "보고서"), anything but a letter kept as it is; null
    /// when a letter would be left standing alone, as with nearly every English word.
    public static string? FromKeys(string typed)
    {
        var made = new StringBuilder(typed.Length);
        bool any = false;
        for (int i = 0; i < typed.Length;)
        {
            if (!char.IsAsciiLetter(typed[i]))
            {
                made.Append(typed[i++]);
                continue;
            }
            int cho = At(ChoKeys, typed, i, 1);
            if (cho < 0) return null;
            int two = At(JungKeys, typed, ++i, 2), jung = two >= 0 ? two : At(JungKeys, typed, i, 1);
            if (jung < 0) return null;
            i += JungKeys[jung].Length;
            // the consonants after it that make one, but for the one the next vowel takes
            int jong = 0;
            for (int n = 2; n > 0 && jong == 0; n--)
                if (At(JongKeys, typed, i, n) is > 0 and var j && At(JungKeys, typed, i + n, 1) < 0) jong = j;
            i += JongKeys[jong].Length;
            made.Append((char)('가' + (cho * JungKeys.Length + jung) * JongKeys.Length + jong));
            any = true;
        }
        return any ? made.ToString() : null;
    }

    /// Which of `keys` the `n` letters of `typed` from `at` on are, or -1. Only a few letters are another one with Shift.
    private static int At(string[] keys, string typed, int at, int n)
    {
        if (at + n > typed.Length) return -1;
        Span<char> now = stackalloc char[n];
        for (int i = 0; i < n; i++)
        {
            char c = typed[at + i];
            now[i] = Shifted.Contains(c) ? c : char.ToLowerInvariant(c);
        }
        for (int i = 0; i < keys.Length; i++)
            if (now.SequenceEqual(keys[i])) return i;
        return -1;
    }

    private const string Shifted = "QWERTOP";

    private static void Put(Span<char> to, ref int n, string keys)
    {
        keys.CopyTo(to[n..]);
        n += keys.Length;
    }

    /// `word` with 와 or 과 after it, as its end is read aloud: "스피커와", "헤드폰 1과".
    public static string And(string word) => word + (Batchim(word) == 0 ? "와" : "과");

    /// `word` with 를 or 을 after it, as its end is read aloud: "U87AI를", "M149를", "건반을".
    public static string Object(string word) => word + (Batchim(word) == 0 ? "를" : "을");

    /// `word` with 로 or 으로 after it, as its end is read aloud: "USB 2로", "믹스 3으로".
    public static string By(string word) => word + (Batchim(word) is 0 or Rieul ? "로" : "으로");

    /// The ㄹ among a syllable's final consonants, which takes 로 where the others take 으로.
    private const int Rieul = 8;

    /// The final consonant the word ends in as it is read, 0 for none: its last syllable's own, or the one of a digit's
    /// or a Latin letter's Korean name (1 일, 3 삼, L 엘, N 엔).
    private static int Batchim(string word)
    {
        const int other = 1; // any final consonant but ㄹ
        char c = word.Length == 0 ? ' ' : char.ToUpperInvariant(word[^1]);
        if (IsSyllable(c)) return (c - '가') % 28;
        return c switch
        {
            '1' or '7' or '8' or 'L' or 'R' => Rieul,
            '0' or '3' or '6' or 'M' or 'N' => other,
            _ => 0,
        };
    }

    private const char Joiner = '\u2060'; // WORD JOINER

    /// Korean words keep together when wrapped (CSS keep-all): a WORD JOINER between syllables.
    /// Display only — copied text comes from the original string, or goes through Unjoin (text selected on screen).
    public static string KeepAll(string s)
    {
        if (s.Length < 2) return s;
        StringBuilder? sb = null;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (i > 0 && IsSyllable(c) && IsSyllable(s[i - 1]))
            {
                sb ??= new StringBuilder(s, 0, i, s.Length + 16);
                sb.Append(Joiner);
            }
            sb?.Append(c);
        }
        return sb?.ToString() ?? s;
    }

    /// Short names under icons (the home's favourites): KeepAll, and a run of kanji, of katakana or of hiragana kept
    /// together too, so Japanese and Chinese names break where the script changes ("クリップボード|履歴"), not inside a
    /// word. A run longer than the line still breaks (TextWrapping.Wrap).
    public static string KeepWords(string s)
    {
        if (s.Length < 2) return s;
        StringBuilder? sb = null;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (i > 0 && Script(c) is int k and > 0 && k == Script(s[i - 1]))
            {
                sb ??= new StringBuilder(s, 0, i, s.Length + 16);
                sb.Append(Joiner);
            }
            sb?.Append(c);
        }
        return sb?.ToString() ?? s;
    }

    /// 1 Hangul syllables, 2 kanji (with 々), 3 katakana (with ー and half-width), 4 hiragana; 0 anything else.
    private static int Script(char c) => c switch
    {
        _ when IsSyllable(c) => 1,
        (>= '一' and <= '鿿') or (>= '㐀' and <= '䶿') or (>= '豈' and <= '﫿') or '々' => 2,
        (>= '゠' and <= 'ヿ') or (>= 'ㇰ' and <= 'ㇿ') or (>= 'ｦ' and <= 'ﾟ') => 3,
        >= 'ぁ' and <= 'ゟ' => 4,
        _ => 0,
    };

    /// What Ui\Markdown.cs draws inline code with: its padding, a space no line break comes off (FIGURE SPACE; the
    /// Markdown view's MdText holds it as drawn room, not shaped), and after . / \ _ - in it a chance to break a long one
    /// there (ZERO WIDTH SPACE). Display only, as KeepAll's joiners.
    public const char CodePad = '\u2007', BreakHint = '\u200B';

    /// The display-only characters undone: shown text back to what was written (a selection copied from the screen) —
    /// KeepAll's joiners, code's break chances and code's padding out ("`a.pdf`를" copies as "a.pdf를", no space put in).
    public static string Unjoin(string s)
    {
        if (s.AsSpan().IndexOfAny(Joiner, BreakHint, CodePad) < 0) return s;
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
            if (c is not Joiner and not BreakHint and not CodePad) sb.Append(c);
        return sb.ToString();
    }
}
