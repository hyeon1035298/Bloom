using System.Collections.Generic;
using System.Text;

namespace Bloom.Ai;

/// The lines of a config.toml as Bloom's small readers of it take them (McpCatalog, CodexEndpoint): each trimmed and cut
/// at its comment (a # outside quotes), blank ones left out, and a value that is an array or inline table still open at
/// its line's end (`args = [`, its items on the next lines) joined with the lines after it until it closes. A table
/// header is never joined: its brackets are its own. A """ or ''' string over several lines is text: no bracket, = or #
/// in it counts, and a line inside it is given trimmed as a line of its own (a #-leading one left out) and never starts a
/// join.
internal static class TomlLines
{
    public static IEnumerable<string> Of(string text)
    {
        var open = new StringBuilder(); // a value not closed yet
        int depth = 0;
        char multi = '\0'; // the quote of a """ or ''' string still open at the last line's end
        foreach (string raw in text.Split('\n'))
        {
            bool inString = multi != '\0';
            string line = Cut(raw.Trim(), ref multi, out int opened, out int value);
            if (open.Length == 0)
            {
                if (line.Length == 0) continue;
                if (inString)
                {
                    if (line[0] != '#') yield return line;
                    continue;
                }
                if (opened <= 0 || line[0] == '[' || value < 0 || line[value..].TrimStart() is not ['[' or '{', ..])
                {
                    yield return line;
                    continue;
                }
                open.Append(line);
                depth = opened;
                continue;
            }
            if (line.Length > 0) open.Append(' ').Append(line);
            depth += opened;
            if (depth > 0) continue;
            yield return open.ToString();
            open.Clear();
        }
        if (open.Length > 0) yield return open.ToString(); // never closed: as far as it goes
    }

    /// The line up to its comment, trimmed. `multi`: the quote of a """ or ''' string open at the line's start, and at its
    /// end on return. `opened`: how many more [ and { it opens than it closes; `value`: where the text after its first =
    /// starts (-1: none). What is in quotes counts for neither.
    private static string Cut(string line, ref char multi, out int opened, out int value)
    {
        opened = 0;
        value = -1;
        char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (multi != '\0')
            {
                if (c == '\\' && multi == '"') i++; // an escape in a """ string: the next character is the string's
                else if (Three(line, i, multi))
                {
                    i += 2;
                    while (i + 1 < line.Length && line[i + 1] == multi) i++; // a quote or two just before the closing three are the string's
                    multi = '\0';
                }
            }
            else if (quote != '\0')
            {
                if (c == '\\' && quote == '"') i++; // an escape in a "basic" string: the next character is the string's
                else if (c == quote) quote = '\0';
            }
            else if (c is '"' or '\'')
            {
                if (Three(line, i, c))
                {
                    multi = c;
                    i += 2;
                }
                else quote = c;
            }
            else if (c == '#') return line[..i].TrimEnd();
            else if (c == '=' && value < 0) value = i + 1;
            else if (c is '[' or '{') opened++;
            else if (c is ']' or '}') opened--;
        }
        return line;
    }

    /// Three of the quote `q` from `i` on.
    private static bool Three(string line, int i, char q) => i + 2 < line.Length && line[i] == q && line[i + 1] == q && line[i + 2] == q;
}
