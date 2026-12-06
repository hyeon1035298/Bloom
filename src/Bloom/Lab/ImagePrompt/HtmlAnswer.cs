using System;
using System.Text.RegularExpressions;

namespace Bloom.Lab;

/// The HTML document in an AI answer: the code fence the answer was asked to use, else the document or `<svg>` itself
/// somewhere in the text. A bare SVG is put into a page with no margin.
internal static partial class HtmlAnswer
{
    public static string? Extract(string text)
    {
        var fence = Fenced().Match(text);
        string body = fence.Success ? fence.Groups[1].Value : text;
        int doc = body.IndexOf("<!doctype", StringComparison.OrdinalIgnoreCase);
        if (doc < 0) doc = body.IndexOf("<html", StringComparison.OrdinalIgnoreCase);
        if (doc >= 0)
        {
            int end = body.LastIndexOf("</html>", StringComparison.OrdinalIgnoreCase);
            return end > doc ? body[doc..(end + "</html>".Length)] : null;
        }
        int svg = body.IndexOf("<svg", StringComparison.OrdinalIgnoreCase);
        int svgEnd = body.LastIndexOf("</svg>", StringComparison.OrdinalIgnoreCase);
        if (svg < 0 || svgEnd < svg) return null;
        return "<!doctype html><html><head><meta charset=\"utf-8\"><style>html,body{margin:0}svg{display:block}</style></head><body>"
            + body[svg..(svgEnd + "</svg>".Length)] + "</body></html>";
    }

    /// The document with a UTF-8 declaration (a page opened from a file has no HTTP header to carry it).
    public static string WithCharset(string html)
    {
        if (html.Contains("charset", StringComparison.OrdinalIgnoreCase)) return html;
        const string Meta = "<meta charset=\"utf-8\">";
        var head = Head().Match(html);
        if (head.Success) return html.Insert(head.Index + head.Length, Meta);
        var root = Root().Match(html);
        return root.Success ? html.Insert(root.Index + root.Length, "<head>" + Meta + "</head>") : Meta + html;
    }

    [GeneratedRegex(@"<head[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Head();

    [GeneratedRegex(@"<html[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Root();

    [GeneratedRegex(@"```(?:html|svg|xml)?[ \t]*\r?\n(.*?)```", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fenced();
}
