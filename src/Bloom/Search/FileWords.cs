using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bloom.Core;

namespace Bloom.Search;

/// The words typed to look for a file, as Everything is asked for them: each word also as the other keyboard layout
/// writes it ("qhrhtj" finds 보고서, "ㄱ데ㅐㄱㅅ" report). A line with Everything's own syntax goes out as it is.
internal sealed class FileWords
{
    private static readonly SearchValues<char> Syntax = SearchValues.Create(":\\*?\"|!<>");

    private readonly string typed;
    private readonly string? other; // the line in the other layout; null: it is none there

    public FileWords(string text)
    {
        typed = text.Trim();
        Names = typed;
        if (typed.AsSpan().ContainsAny(Syntax)) return;
        string[] words = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var others = Array.ConvertAll(words, Other);
        if (others.Any(o => o is not null))
        {
            other = string.Join(' ', words.Select((w, i) => others[i] ?? w));
            Names = string.Join(' ', words.Select((w, i) => others[i] is { } o ? $"<{w}|{o}>" : w));
        }
        Itself = other is null ? $"<{Whole(typed)}>" : $"<{Whole(typed)}|{Whole(other)}>";
    }

    /// Names with these words in them.
    public string Names { get; }

    /// Names that are the line itself, with any extension or none; null for Everything's own syntax.
    public string? Itself { get; }

    /// Whether `f` is named so.
    public bool Is(EvItem f) => Itself is not null && (Same(f.Name) || Same(Path.GetFileNameWithoutExtension(f.Name.AsSpan())));

    /// `found` with what is named so before the rest, each part in its order.
    public List<EvItem> First(List<EvItem> found) => found.Exists(Is) ? [.. found.Where(Is), .. found.Where(f => !Is(f))] : found;

    private bool Same(ReadOnlySpan<char> name) => name.Equals(typed, StringComparison.OrdinalIgnoreCase) || other is not null && name.Equals(other, StringComparison.OrdinalIgnoreCase);

    private static string Whole(string line) => $"wfn:\"{line}\"|wfn:\"{line}.*\"";

    /// Hangul typed for a word of another language has a letter standing alone in it nearly always; whole syllables are
    /// taken for what they are.
    internal static string? Other(string word) =>
        !Hangul.HasHangul(word) ? Hangul.FromKeys(word) : word.Any(Hangul.IsCompatJamo) ? Hangul.Keys(word) : null;
}
