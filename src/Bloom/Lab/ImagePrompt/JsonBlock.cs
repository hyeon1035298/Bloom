using System.Text.Json;

namespace Bloom.Lab;

/// The JSON object inside an AI answer that is meant to be one: surrounded by prose, in a code fence, or followed by
/// notes. Braces inside strings do not count.
internal static class JsonBlock
{
    /// The first object in `text` that parses (as text), or null.
    public static string? Find(string text)
    {
        for (int start = text.IndexOf('{'); start >= 0; start = text.IndexOf('{', start + 1))
        {
            int end = EndOf(text, start);
            if (end < 0) continue;
            string candidate = text.Substring(start, end - start + 1);
            try
            {
                using var doc = JsonDocument.Parse(candidate);
                if (doc.RootElement.ValueKind == JsonValueKind.Object) return candidate;
            }
            catch (JsonException)
            {
                // not JSON: a later brace may start the real one
            }
        }
        return null;
    }

    /// The index of the brace that closes the one at `start`, or -1 when the text ends first.
    private static int EndOf(string text, int start)
    {
        int depth = 0;
        bool inString = false;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                if (c == '\\') i++;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') inString = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return i;
        }
        return -1;
    }
}
