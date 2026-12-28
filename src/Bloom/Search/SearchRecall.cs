using System;
using System.Collections.Generic;

namespace Bloom.Search;

/// Completed lines in this launcher's lifetime only, separate from the saved weights of picked results.
internal sealed class SearchRecall
{
    private const int Capacity = 20, Longest = 1024;
    private readonly List<string> lines = [];
    private string? pending;
    private int at = -1;

    public bool Any => lines.Count > 0;

    public void Typed(string text)
    {
        if (text.Length == 0) Finish();
        else
        {
            at = -1;
            pending = text;
        }
    }

    /// A clear, another view or dismissal ends one search. Leave out long pastes and board invitations with a key.
    public void Finish()
    {
        string? line = pending;
        pending = null;
        at = -1;
        if (line is null || line.Length > Longest || string.IsNullOrWhiteSpace(line) ||
            line.Contains("#k=", StringComparison.OrdinalIgnoreCase)) return;
        lines.Remove(line);
        lines.Insert(0, line);
        if (lines.Count > Capacity) lines.RemoveAt(Capacity);
    }

    /// From an empty line, then while the recalled words are still selected. A newer step past the last clears it.
    public string? Step(bool older, string text, int selected)
    {
        if (text.Length == 0)
        {
            if (!older || lines.Count == 0) return null;
            at = 0;
        }
        else
        {
            if (at < 0 || selected != text.Length || text != lines[at]) return null;
            at = older ? Math.Min(lines.Count - 1, at + 1) : at - 1;
        }
        return at < 0 ? "" : lines[at];
    }
}
