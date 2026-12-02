using System.Text;

namespace Bloom.Ai;

/// Web-search citations (U+E200 … U+E201, and the spaces after) taken out of streamed text, a marker split across
/// deltas too (CodexSession.Clean does the same to whole messages).
internal sealed class CitationFilter
{
    private bool inside, trimming;

    public void Reset() => inside = trimming = false;

    public string Take(string text)
    {
        if (!inside && !trimming && text.IndexOf('\uE200') < 0) return text;
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (inside)
            {
                if (c == '\uE201')
                {
                    inside = false;
                    trimming = true;
                }
                continue;
            }
            if (trimming && c is ' ' or '\t') continue;
            trimming = false;
            if (c == '\uE200') inside = true;
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
