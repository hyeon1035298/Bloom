using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Bloom.Search;

internal sealed partial class UserCommands
{
    [GeneratedRegex(@"\{(?:date(?::(?<format>[^{}\r\n]{1,80}))?|time|clipboard|input|cursor|selection)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SnippetField();

    /// Read the template once. A word pasted from the clipboard or the selection is never another field.
    public static (string Text, int Left) Snippet(string body, string input, Func<string> clipboard, string selection, DateTime? now = null)
    {
        string source = SnippetText(body);
        if (!source.Contains('{')) return (source, 0);
        var at = now ?? DateTime.Now;
        var text = new StringBuilder(source.Length);
        int from = 0, cursor = -1;
        string? copied = null;
        foreach (Match m in SnippetField().Matches(source))
        {
            text.Append(source, from, m.Index - from);
            from = m.Index + m.Length;
            switch (m.Value.ToLowerInvariant())
            {
                case "{cursor}":
                    if (cursor < 0) cursor = text.Length;
                    break;
                case "{selection}": text.Append(selection); break;
                case "{clipboard}": text.Append(copied ??= clipboard()); break;
                case "{input}": text.Append(input.Trim()); break;
                case "{time}": text.Append(at.ToString("HH:mm")); break;
                default:
                    try
                    {
                        text.Append(at.ToString(m.Groups["format"].Success ? m.Groups["format"].Value : "yyyy-MM-dd"));
                    }
                    catch (FormatException)
                    {
                        text.Append(m.Value);
                    }
                    break;
            }
        }
        text.Append(source, from, source.Length - from);
        string result = text.ToString();
        // Editors step over a displayed character, not each UTF-16 code unit. CRLF counts as one step too.
        return (result, cursor < 0 ? 0 : new StringInfo(result[cursor..]).LengthInTextElements);
    }
}
