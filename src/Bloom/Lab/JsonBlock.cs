using System.Text.Json;

namespace Bloom.Lab;

/// The JSON inside an AI answer that is meant to be one: surrounded by prose, in a code fence, or followed by notes.
/// Brackets inside strings do not count.
internal static class JsonBlock
{
    /// The first object in `text` that parses with `options` (as text), or null.
    public static string? Find(string? text, JsonDocumentOptions options = default)
    {
        if (string.IsNullOrEmpty(text)) return null;
        for (int start = text.IndexOf('{'); start >= 0; start = text.IndexOf('{', start + 1))
        {
            int end = Closing(text, start);
            if (end < 0) continue;
            string candidate = text.Substring(start, end - start + 1);
            try
            {
                using var doc = JsonDocument.Parse(candidate, options);
                if (doc.RootElement.ValueKind == JsonValueKind.Object) return candidate;
            }
            catch (JsonException)
            {
                // not JSON: a later brace may start the real one
            }
        }
        return null;
    }

    /// The index of the bracket that closes the `{` or `[` at `open`, outside strings; -1 when the text ends first.
    public static int Closing(string text, int open)
    {
        int depth = 0;
        bool inString = false;
        for (int i = open; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                if (c == '\\') i++;
                else if (c == '"') inString = false;
                continue;
            }
            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '[' or '{':
                    depth++;
                    break;
                case ']' or '}':
                    if (--depth == 0) return i;
                    break;
            }
        }
        return -1;
    }
}
