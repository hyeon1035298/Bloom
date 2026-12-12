using System;

namespace Bloom.Board.A2ui;

/// The URL rules for live cards. Media (Image, Video, AudioPlayer, a Video's poster) may be http, https, data or
/// relative; a link openUrl opens may be http or https only. Tabs, carriage returns and line feeds are dropped and
/// the ends trimmed before checking (a browser ignores them, so "java\tscript:" must not slip past), an http(s) URL
/// needs "//" and a host, and "//host" or "\\host" (another origin without a scheme) are refused.
internal static class A2uiUrls
{
    /// The URL as checked, or null when media may not load from it.
    public static string? Media(string? url)
    {
        string? clean = Clean(url);
        if (clean is null) return null;
        string? scheme = Scheme(clean);
        if (scheme is null) return IsOtherOrigin(clean) ? null : clean;
        return scheme switch
        {
            "http" or "https" => HasHost(clean, scheme) ? clean : null,
            "data" => clean,
            _ => null,
        };
    }

    /// The URL as checked, or null when openUrl may not open it.
    public static string? Link(string? url)
    {
        string? clean = Clean(url);
        if (clean is null) return null;
        string? scheme = Scheme(clean);
        return scheme is "http" or "https" && HasHost(clean, scheme) && Uri.TryCreate(clean, UriKind.Absolute, out _) ? clean : null;
    }

    private static string? Clean(string? url)
    {
        if (url is null) return null;
        string text = url.Replace("\t", "", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal).Trim();
        return text.Length == 0 ? null : text;
    }

    /// The lower-case scheme before the first ':', or null when the text has none (a relative URL).
    private static string? Scheme(string url)
    {
        int colon = url.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0) return null;
        string scheme = url[..colon];
        if (!char.IsAsciiLetter(scheme[0])) return null;
        foreach (char c in scheme)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '.')) return null;
        }
        // a ':' after the first '/', '?' or '#' belongs to the path of a relative URL
        int stop = url.IndexOfAny(['/', '?', '#', '\\']);
        if (stop >= 0 && stop < colon) return null;
        return scheme.ToLowerInvariant();
    }

    private static bool IsOtherOrigin(string url) =>
        url.Length >= 2 && (url[0] is '/' or '\\') && (url[1] is '/' or '\\');

    private static bool HasHost(string url, string scheme)
    {
        string rest = url[(scheme.Length + 1)..];
        if (!rest.StartsWith("//", StringComparison.Ordinal)) return false;
        string authority = rest[2..];
        int end = authority.IndexOfAny(['/', '?', '#', '\\']);
        if (end >= 0) authority = authority[..end];
        int at = authority.LastIndexOf('@');
        string host = at >= 0 ? authority[(at + 1)..] : authority;
        return host.Length > 0 && host[0] != ':';
    }
}
