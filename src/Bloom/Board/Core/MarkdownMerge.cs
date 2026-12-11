using System;
using System.Collections.Generic;

namespace Bloom.Board.Core;

/// The outcome of a three-way merge. On a conflict MergedText holds both sides between conflict markers and
/// ConflictCopyText the whole incoming text, so nothing either side wrote is lost.
internal sealed record MarkdownMergeResult(string MergedText, bool HasConflict, string? ConflictCopyText);

/// Three-way line merge of a Markdown card or linked .md file edited in two places since a common base. Changes in
/// different places (with at least one untouched line between them) are both kept; changes to the same lines that
/// differ are kept side by side between git-style markers. Deterministic: the same three texts always merge the same.
internal static class MarkdownMerge
{
    public const string OursMarker = "<<<<<<<";
    public const string SeparatorMarker = "=======";
    public const string TheirsMarker = ">>>>>>>";

    /// Above this many line pairs between the shared start and end, the middle is merged as one block (no line diff).
    private const long MaxDiffCells = 4_000_000;

    public static MarkdownMergeResult Merge(string? baseText, string? oursText, string? theirsText, string oursLabel = "ours", string theirsLabel = "theirs")
    {
        string original = baseText ?? "", ours = oursText ?? "", theirs = theirsText ?? "";
        if (ours == theirs || original == theirs) return new MarkdownMergeResult(ours, false, null);
        if (original == ours) return new MarkdownMergeResult(theirs, false, null);

        bool origBom = StripBom(original, out string origBody);
        bool oursBom = StripBom(ours, out string oursBody);
        StripBom(theirs, out string theirsBody);
        _ = origBom;

        string newline = DetectNewline(oursBody) ?? DetectNewline(origBody) ?? DetectNewline(theirsBody) ?? "\n";
        string[] b = Lines(origBody, out bool origTrailing);
        string[] o = Lines(oursBody, out bool oursTrailing);
        string[] t = Lines(theirsBody, out bool theirsTrailing);
        int[] toOurs = Match(b, o), toTheirs = Match(b, t);

        var merged = new List<string>(Math.Max(o.Length, t.Length) + 8);
        bool conflict = false;
        int i = 0, a = 0, c = 0; // next line of base, ours, theirs
        while (true)
        {
            // the next base line both sides kept: everything before it is one chunk
            int j = i;
            while (j < b.Length && (toOurs[j] < 0 || toTheirs[j] < 0)) j++;
            int oursEnd = j < b.Length ? toOurs[j] : o.Length;
            int theirsEnd = j < b.Length ? toTheirs[j] : t.Length;
            conflict |= Chunk(merged, b[i..j], o[a..oursEnd], t[c..theirsEnd], oursLabel, theirsLabel);
            if (j >= b.Length) break;
            merged.Add(b[j]);
            i = j + 1;
            a = oursEnd + 1;
            c = theirsEnd + 1;
        }
        bool trailingNewline = oursTrailing != origTrailing ? oursTrailing : theirsTrailing;
        string text = (oursBom ? "\uFEFF" : "") + string.Join(newline, merged) + (trailingNewline ? newline : "");
        return new MarkdownMergeResult(text, conflict, conflict ? theirs : null);
    }

    /// One stretch between lines both sides kept. True when the two sides changed it differently.
    private static bool Chunk(List<string> merged, string[] original, string[] ours, string[] theirs, string oursLabel, string theirsLabel)
    {
        if (Same(ours, theirs) || Same(original, theirs))
        {
            merged.AddRange(ours);
            return false;
        }
        if (Same(original, ours))
        {
            merged.AddRange(theirs);
            return false;
        }
        merged.Add(OursMarker + " " + oursLabel);
        merged.AddRange(ours);
        merged.Add(SeparatorMarker);
        merged.AddRange(theirs);
        merged.Add(TheirsMarker + " " + theirsLabel);
        return true;
    }

    private static bool Same(string[] x, string[] y)
    {
        if (x.Length != y.Length) return false;
        for (int k = 0; k < x.Length; k++)
            if (!string.Equals(x[k], y[k], StringComparison.Ordinal)) return false;
        return true;
    }

    private static bool StripBom(string text, out string stripped)
    {
        if (text.StartsWith('\uFEFF'))
        {
            stripped = text[1..];
            return true;
        }
        stripped = text;
        return false;
    }

    private static string? DetectNewline(string text)
    {
        if (text.Contains("\r\n", StringComparison.Ordinal)) return "\r\n";
        if (text.Contains('\n') || text.Contains('\r')) return "\n";
        return null;
    }

    /// Lines without their breaks; separates a single trailing break so EOF newlines never invent phantom blank lines.
    private static string[] Lines(string text, out bool endsWithNewline)
    {
        string normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        endsWithNewline = normalized.EndsWith('\n');
        if (endsWithNewline) normalized = normalized[..^1];
        return normalized.Length == 0 && !endsWithNewline ? [] : normalized.Split('\n');
    }

    /// For each line of `from`, the line of `to` it matches in a longest common subsequence, or -1. Both orders rise.
    private static int[] Match(string[] from, string[] to)
    {
        var match = new int[from.Length];
        Array.Fill(match, -1);
        int start = 0;
        while (start < from.Length && start < to.Length && string.Equals(from[start], to[start], StringComparison.Ordinal))
        {
            match[start] = start;
            start++;
        }
        int end = 0;
        while (end < from.Length - start && end < to.Length - start
            && string.Equals(from[from.Length - 1 - end], to[to.Length - 1 - end], StringComparison.Ordinal))
        {
            match[from.Length - 1 - end] = to.Length - 1 - end;
            end++;
        }
        int n = from.Length - start - end, m = to.Length - start - end;
        if (n == 0 || m == 0 || (long)n * m > MaxDiffCells) return match;

        // lcs[x, y] = longest common subsequence of from[start + x ..] and to[start + y ..], one row of m + 1 per x
        var lcs = new int[(n + 1) * (m + 1)];
        int width = m + 1;
        for (int x = n - 1; x >= 0; x--)
            for (int y = m - 1; y >= 0; y--)
                lcs[(x * width) + y] = string.Equals(from[start + x], to[start + y], StringComparison.Ordinal)
                    ? lcs[((x + 1) * width) + y + 1] + 1
                    : Math.Max(lcs[((x + 1) * width) + y], lcs[(x * width) + y + 1]);
        int p = 0, q = 0;
        while (p < n && q < m)
        {
            if (string.Equals(from[start + p], to[start + q], StringComparison.Ordinal) && lcs[(p * width) + q] == lcs[((p + 1) * width) + q + 1] + 1)
            {
                match[start + p] = start + q;
                p++;
                q++;
            }
            else if (lcs[((p + 1) * width) + q] >= lcs[(p * width) + q + 1]) p++;
            else q++;
        }
        return match;
    }
}
